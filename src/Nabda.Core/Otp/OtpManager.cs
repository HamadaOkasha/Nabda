using Abp.Auditing;
using Abp.Configuration;
using Abp.Configuration.Startup;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.Timing;
using Nabda.Configuration;
using Nabda.Locking;
using Nabda.Notifications;
using Nabda.Validation;
using Nabda.Web;
using System;
using System.Buffers.Binary;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Transactions;

namespace Nabda.Otp;

/// <summary>
/// Sends one-time codes to phones and checks them.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="RequestAsync"/> gives a reference. <see cref="VerifyAsync"/> turns the reference and the code
/// into a proof, which the next step passes to <see cref="ConsumeAsync"/> inside its own transaction.
/// </para>
/// <para>
/// A code goes by WhatsApp, and by SMS if WhatsApp fails or, on request, with <see cref="SendBySmsAsync"/>. It
/// is the same code with the same attempts and expiry, and at most one SMS backup is paid for.
/// </para>
/// <para>
/// Accounts are never looked at, so the answers do not tell whether a phone is registered. A service that
/// takes a code or a proof must be marked with <c>[DisableAuditing]</c>.
/// </para>
/// </remarks>
public class OtpManager : DomainService
{
    /// <summary>The name of the WhatsApp template of a code.</summary>
    public const string TemplateName = "Otp";

    /// <summary>
    /// Anyone can ask for these codes on the public pages, without a robot check. They may use only a part of the limits
    /// of a phone and of the platform, so that password resets and registrations always have the rest.
    /// </summary>
    public static readonly OtpPurpose[] PublicPurposes =
    {
        OtpPurpose.Booking, OtpPurpose.BookingAccess, OtpPurpose.PatientPasswordReset
    };

    private const int PublicPercent = 70;

    private static readonly TimeSpan Hour = TimeSpan.FromHours(1);
    private static readonly TimeSpan Day = TimeSpan.FromDays(1);

    /// <summary>A code with less time left is not worth an SMS.</summary>
    private static readonly TimeSpan MinBackupLifetime = TimeSpan.FromSeconds(60);

    private readonly IOtpCodeRepository _codes;
    private readonly IAppLock _appLock;
    private readonly NotificationManager _notifications;
    private readonly IClientInfoProvider _clientInfo;
    private readonly IAbpStartupConfiguration _configuration;
    private readonly IOtpAlert _alert;
    private readonly OtpAlertThrottle _alertThrottle;

    public OtpManager(
        IOtpCodeRepository codes,
        IAppLock appLock,
        NotificationManager notifications,
        IClientInfoProvider clientInfo,
        IAbpStartupConfiguration configuration,
        IOtpAlert alert,
        OtpAlertThrottle alertThrottle)
    {
        _codes = codes;
        _appLock = appLock;
        _notifications = notifications;
        _clientInfo = clientInfo;
        _configuration = configuration;
        _alert = alert;
        _alertThrottle = alertThrottle;

        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <summary>Short, because a person is waiting for the answer. For SMS.</summary>
    public TimeSpan SendTimeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Shorter, because an SMS is sent after it.</summary>
    public TimeSpan WhatsAppTimeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Sends a new code in the current language. It commits before sending, so it must not be called in a
    /// transaction: a service that calls it needs <c>[UnitOfWork(IsDisabled = true)]</c>.
    /// </summary>
    /// <param name="tenantId">The clinic the message is for, kept in the notification log.</param>
    public async Task<OtpRequestResult> RequestAsync(
        string phoneNumber,
        OtpPurpose purpose,
        string referenceId = null,
        int? tenantId = null)
    {
        // Checked here too, before a code is saved that could not be sent.
        CheckNotInTransaction();

        if (!PhoneNumbers.TryNormalize(phoneNumber, out var phone))
        {
            return new OtpRequestResult(OtpRequestStatus.InvalidPhone);
        }

        // The code comes from a random seed, so that the SMS backup can send the same one.
        var seed = RandomNumberGenerator.GetBytes(OtpCode.SeedLength);
        var code = DeriveCode(seed);
        var otp = new OtpCode
        {
            PublicId = Guid.NewGuid(),
            Phone = phone,
            Purpose = purpose,
            ReferenceId = referenceId,
            CodeSeed = _notifications.IsEnabled(NotificationChannel.WhatsApp) ? seed : null,
            ClientIp = ClientAddresses.GetKey(_clientInfo.ClientIpAddress),
            ClientNetwork = ClientAddresses.GetNetwork(_clientInfo.ClientIpAddress)
        };
        otp.CodeHash = HashCode(otp.PublicId, phone, purpose, code);
        var text = L("OtpMessage", code);
        var template = new MessageTemplate(
            TemplateName, CultureInfo.CurrentUICulture.Name, new[] { new TemplateValue("Code", code) });

        var resend = TimeSpan.FromSeconds(await GetAsync(AppSettingNames.OtpResendSeconds));

        var wait = await InTransactionAsync(() => TryInsertAsync(otp, resend));
        if (wait > TimeSpan.Zero)
        {
            return new OtpRequestResult(OtpRequestStatus.LimitReached, ResendAfterSeconds: Seconds(wait));
        }

        var result = await SendAsync(otp, text, template, resend, tenantId);
        await TryRaiseAlertsAsync();

        return result;
    }

    /// <summary>
    /// Sends a code again, by SMS, when its WhatsApp message did not arrive. Refused before the resend wait, if
    /// the code is verified, out of attempts or about to expire, after one SMS backup, and at the daily limit of
    /// the phone or the limits of the platform. The expiry is not extended. It must not be called in a transaction.
    /// </summary>
    public async Task<OtpRequestResult> SendBySmsAsync(
        Guid reference,
        string phoneNumber,
        OtpPurpose purpose,
        int? tenantId = null)
    {
        CheckNotInTransaction();

        var refused = new OtpRequestResult(OtpRequestStatus.NotAllowed);
        if (!PhoneNumbers.TryNormalize(phoneNumber, out var phone) ||
            !_notifications.IsEnabled(NotificationChannel.Sms))
        {
            return refused;
        }

        var otp = await InTransactionAsync(() => _codes.FirstOrDefaultAsync(
            c => c.PublicId == reference && c.Phone == phone && c.Purpose == purpose));
        if (otp?.CodeSeed == null)
        {
            return refused;
        }

        var code = DeriveCode(otp.CodeSeed);

        // A code that would not be accepted is not sent, as after a change of the pass phrase.
        if (!CryptographicOperations.FixedTimeEquals(otp.CodeHash, HashCode(reference, phone, purpose, code)))
        {
            return refused;
        }

        var text = L("OtpMessage", code);
        var resend = TimeSpan.FromSeconds(await GetAsync(AppSettingNames.OtpResendSeconds));
        if (!await TryClaimBackupAsync(otp, resend, MinBackupLifetime))
        {
            return refused;
        }

        var result = new OtpRequestResult(
            OtpRequestStatus.Sent, reference, Seconds(resend), NotificationChannel.Sms);
        try
        {
            await _notifications.SendAsync(
                NotificationChannel.Sms, phone, null, text, timeout: SendTimeout, tenantId: tenantId);

            // The code is on its way now, so the resend wait applies to it again.
            if (otp.SendFailedAt != null)
            {
                await SetSendFailedAtAsync(otp.Id, null);
            }
        }
        catch (Exception exception)
        {
            // The claim stays: the provider may have the message, and charge for it.
            Logger.Warn($"OTP {otp.PublicId} was not sent by SMS: {exception.GetType().Name}.");
            result = result with { Status = OtpRequestStatus.SendFailed };
        }

        await TryRaiseAlertsAsync();

        return result;
    }

    private async Task<OtpRequestResult> SendAsync(
        OtpCode otp, string text, MessageTemplate template, TimeSpan resend, int? tenantId)
    {
        var channel = otp.CodeSeed == null ? NotificationChannel.Sms : NotificationChannel.WhatsApp;

        // Read here, because a failure must be known to allow or refuse a later SMS.
        async Task<bool> ClaimBackupAsync()
        {
            var claimed = await TryClaimBackupAsync(otp, TimeSpan.Zero, TimeSpan.Zero);
            if (claimed)
            {
                channel = NotificationChannel.Sms;
            }

            return claimed;
        }

        bool CanSendBySms() => channel == NotificationChannel.WhatsApp && _notifications.IsEnabled(NotificationChannel.Sms);

        try
        {
            await _notifications.SendToPhoneAsync(
                otp.Phone,
                text,
                template,
                tenantId: tenantId,
                whatsAppTimeout: WhatsAppTimeout,
                smsTimeout: SendTimeout,
                claimBackup: ClaimBackupAsync);
        }
        catch (Exception exception)
        {
            // Only the type: the message of a provider error can quote the text.
            Logger.Warn($"OTP {otp.PublicId} was not sent: {exception.GetType().Name}.");
            await SetSendFailedAtAsync(otp.Id, Clock.Now);

            return new OtpRequestResult(
                OtpRequestStatus.SendFailed, otp.PublicId, Channel: channel, CanSendBySms: CanSendBySms());
        }

        return new OtpRequestResult(
            OtpRequestStatus.Sent, otp.PublicId, Seconds(resend), channel, CanSendBySms());
    }

    private Task<bool> SetSendFailedAtAsync(long id, DateTime? time)
    {
        return InTransactionAsync(async () =>
        {
            var saved = await _codes.GetAsync(id);
            saved.SendFailedAt = time;
            return true;
        });
    }

    /// <summary>
    /// Takes the one SMS backup of a code, before it is sent, so that parallel requests pay for one message.
    /// </summary>
    private async Task<bool> TryClaimBackupAsync(OtpCode otp, TimeSpan resend, TimeSpan minLifetime)
    {
        var maxAttempts = await GetAsync(AppSettingNames.OtpMaxAttempts);

        return await InTransactionAsync(async () =>
        {
            // The same locks, in the same order, as for a new code.
            await _appLock.AcquireAsync("Otp:" + otp.Phone);
            var now = Clock.Now;

            var wait = Max(
                await WaitForMessagesAsync(c => c.Phone == otp.Phone && c.SendFailedAt == null, resend, 1, now),
                await PhoneDayWaitAsync(otp, now));
            if (wait > TimeSpan.Zero)
            {
                return false;
            }

            await _appLock.AcquireAsync("Otp:Platform");
            now = Clock.Now;

            wait = await PlatformWaitAsync(otp.Purpose, now);

            return wait <= TimeSpan.Zero &&
                await _codes.TryClaimSmsBackupAsync(otp.Id, now, now + minLifetime, maxAttempts);
        });
    }

    private async Task<TimeSpan> PlatformWaitAsync(OtpPurpose purpose, DateTime now)
    {
        var perHour = await GetAsync(AppSettingNames.OtpPlatformPerHour);
        var perDay = await GetAsync(AppSettingNames.OtpPlatformPerDay);
        var wait = Max(
            await WaitForMessagesAsync(c => true, Hour, perHour, now),
            await WaitForMessagesAsync(c => true, Day, perDay, now));

        return !PublicPurposes.Contains(purpose)
            ? wait
            : Max(wait, Max(
                await WaitForMessagesAsync(c => PublicPurposes.Contains(c.Purpose), Hour, PublicShare(perHour), now),
                await WaitForMessagesAsync(c => PublicPurposes.Contains(c.Purpose), Day, PublicShare(perDay), now)));
    }

    private async Task<TimeSpan> PhoneDayWaitAsync(OtpCode otp, DateTime now)
    {
        var limit = await GetAsync(AppSettingNames.OtpPerPhonePerDay);
        var wait = await WaitForMessagesAsync(c => c.Phone == otp.Phone, Day, limit, now);

        return !PublicPurposes.Contains(otp.Purpose)
            ? wait
            : Max(wait, await WaitForMessagesAsync(
                c => c.Phone == otp.Phone && PublicPurposes.Contains(c.Purpose), Day, PublicShare(limit), now));
    }

    private async Task<TimeSpan> PhoneHourWaitAsync(OtpCode otp, DateTime now)
    {
        var limit = await GetAsync(AppSettingNames.OtpPerPhonePerHour);
        var wait = await WaitAsync(c => c.Phone == otp.Phone, Hour, limit, now);

        return !PublicPurposes.Contains(otp.Purpose)
            ? wait
            : Max(wait, await WaitAsync(
                c => c.Phone == otp.Phone && PublicPurposes.Contains(c.Purpose), Hour, PublicShare(limit), now));
    }

    private static int PublicShare(int limit)
    {
        return (int)Math.Ceiling(limit * PublicPercent / 100m);
    }

    private void CheckNotInTransaction()
    {
        for (var unitOfWork = UnitOfWorkManager.Current as IUnitOfWork; unitOfWork != null; unitOfWork = unitOfWork.Outer)
        {
            if (unitOfWork.Options.IsTransactional == true)
            {
                throw new InvalidOperationException("A code cannot be sent inside a transaction.");
            }
        }
    }

    private async Task TryRaiseAlertsAsync()
    {
        try
        {
            await RaiseAlertsAsync();
        }
        catch (Exception exception)
        {
            // The code is already on its way, so the caller must get its reference.
            Logger.Warn($"OTP alerts could not be raised: {exception.GetType().Name}.");
        }
    }

    /// <summary>The code that is still waiting to be entered for this operation, such as after a form was sent twice.</summary>
    /// <returns>Its reference, or null.</returns>
    public Task<Guid?> FindWaitingAsync(string phone, OtpPurpose purpose, string referenceId)
    {
        return InTransactionAsync(async () =>
        {
            var now = Clock.Now;
            var codes = await _codes.GetAllListAsync(c =>
                c.Phone == phone && c.Purpose == purpose && c.ReferenceId == referenceId &&
                c.VerifiedAt == null && c.SendFailedAt == null && c.ExpiresAt > now);

            return codes.OrderByDescending(c => c.CreationTime).FirstOrDefault()?.PublicId;
        });
    }

    /// <summary>
    /// Every call for a code counts as an attempt and is committed, even if the caller rolls back.
    /// </summary>
    /// <returns>The proof, or null if the code was not accepted.</returns>
    public async Task<string> VerifyAsync(Guid reference, string phoneNumber, OtpPurpose purpose, string code)
    {
        if (!PhoneNumbers.TryNormalize(phoneNumber, out var phone))
        {
            return null;
        }

        // Arabic keyboards type their own digits.
        var digits = new string((code ?? "")
            .Trim()
            .Select(c => char.IsDigit(c) ? (char)('0' + (int)char.GetNumericValue(c)) : c)
            .ToArray());
        var maxAttempts = await GetAsync(AppSettingNames.OtpMaxAttempts);
        var proofLifetime = TimeSpan.FromMinutes(await GetAsync(AppSettingNames.OtpProofMinutes));

        return await InTransactionAsync(async () =>
        {
            var now = Clock.Now;

            // Counted before comparing, so that parallel guesses cannot get more than the limit.
            if (!await _codes.TryCountAttemptAsync(reference, phone, purpose, now, maxAttempts))
            {
                return null;
            }

            var otp = await _codes.FirstOrDefaultAsync(c => c.PublicId == reference);
            if (!CryptographicOperations.FixedTimeEquals(otp.CodeHash, HashCode(reference, phone, purpose, digits)))
            {
                return null;
            }

            var proof = RandomNumberGenerator.GetBytes(32);

            return await _codes.TryMarkVerifiedAsync(otp.Id, now, SHA256.HashData(proof), now + proofLifetime)
                ? Convert.ToHexString(proof)
                : null;
        });
    }

    /// <summary>Whether the right code was already entered: a form that was sent twice, not a wrong code.</summary>
    public Task<bool> IsVerifiedAsync(Guid reference)
    {
        return InTransactionAsync(async () =>
            await _codes.CountAsync(c => c.PublicId == reference && c.VerifiedAt != null) > 0);
    }

    /// <summary>
    /// Uses up a proof inside the caller's transaction, so a rollback makes it usable again.
    /// </summary>
    /// <returns>The verified phone, or null if the proof cannot be used.</returns>
    public async Task<string> ConsumeAsync(string proof, OtpPurpose purpose)
    {
        if (UnitOfWorkManager.Current?.Options.IsTransactional != true)
        {
            throw new InvalidOperationException("A proof can only be used inside a transaction.");
        }

        var bytes = new byte[32];
        if (proof?.Length != bytes.Length * 2 ||
            Convert.FromHexString(proof, bytes, out _, out _) != System.Buffers.OperationStatus.Done)
        {
            return null;
        }

        var hash = SHA256.HashData(bytes);

        // Platform data is in the host database.
        using (UnitOfWorkManager.Current.SetTenantId(null))
        {
            return await _codes.TryConsumeAsync(hash, purpose, Clock.Now)
                ? (await _codes.FirstOrDefaultAsync(c => c.ProofHash == hash)).Phone
                : null;
        }
    }

    /// <returns>Zero if the code was saved, and otherwise how long a limit still applies.</returns>
    private async Task<TimeSpan> TryInsertAsync(OtpCode otp, TimeSpan resend)
    {
        // Makes parallel requests for one phone count each other.
        await _appLock.AcquireAsync("Otp:" + otp.Phone);
        var now = Clock.Now;

        var wait = Max(
            // A failed send waives this wait, but not the hourly limit.
            await WaitForMessagesAsync(c => c.Phone == otp.Phone && c.SendFailedAt == null, resend, 1, now),
            Max(await PhoneHourWaitAsync(otp, now), await PhoneDayWaitAsync(otp, now)));
        if (wait > TimeSpan.Zero)
        {
            return wait;
        }

        // The address and platform limits count other phones. Always taken after the phone's lock.
        await _appLock.AcquireAsync("Otp:Platform");
        now = Clock.Now;

        wait = Max(
            await WaitAsync(c => c.ClientIp == otp.ClientIp, TimeSpan.FromMinutes(1),
                await GetAsync(AppSettingNames.OtpPerIpPerMinute), now),
            await WaitAsync(c => c.ClientIp == otp.ClientIp, Hour,
                await GetAsync(AppSettingNames.OtpPerIpPerHour), now));

        if (otp.ClientNetwork != null)
        {
            wait = Max(wait, await WaitAsync(c => c.ClientNetwork == otp.ClientNetwork, Hour,
                await GetAsync(AppSettingNames.OtpPerNetworkPerHour), now));
        }

        wait = Max(wait, await PlatformWaitAsync(otp.Purpose, now));
        if (wait > TimeSpan.Zero)
        {
            return wait;
        }

        otp.CreationTime = now;
        otp.ExpiresAt = now + TimeSpan.FromMinutes(await GetAsync(AppSettingNames.OtpCodeMinutes));
        await _codes.InsertAsync(otp);

        return TimeSpan.Zero;
    }

    /// <summary>How long until fewer than <paramref name="limit"/> matching codes are in the window.</summary>
    private async Task<TimeSpan> WaitAsync(
        Expression<Func<OtpCode, bool>> filter, TimeSpan window, int limit, DateTime now)
    {
        var blocking = await _codes.GetNthNewestTimeAsync(filter, now - window, limit);

        return Until(blocking, window, now);
    }

    /// <summary>The same, for messages: each code and each SMS backup.</summary>
    private async Task<TimeSpan> WaitForMessagesAsync(
        Expression<Func<OtpCode, bool>> filter, TimeSpan window, int limit, DateTime now)
    {
        var blocking = await _codes.GetNthNewestMessageTimeAsync(filter, now - window, limit);

        return Until(blocking, window, now);
    }

    private static TimeSpan Until(DateTime? blocking, TimeSpan window, DateTime now)
    {
        return blocking == null ? TimeSpan.Zero : blocking.Value + window - now;
    }

    private async Task RaiseAlertsAsync()
    {
        var limit = await GetAsync(AppSettingNames.OtpPlatformPerHour);
        var minSample = await GetAsync(AppSettingNames.OtpAlertMinSample);
        var minPercent = await GetAsync(AppSettingNames.OtpAlertVerifiedPercent);

        var (sent, total, verified) = await InTransactionAsync(async () =>
        {
            var now = Clock.Now;
            var since = now - Hour;

            // Recent codes are those whose time ran out in the last hour: newer ones may still be entered.
            return (
                await _codes.CountAsync(c => c.CreationTime > since) +
                    await _codes.CountAsync(c => c.SmsBackupAt > since),
                await _codes.CountAsync(c => c.ExpiresAt > since && c.ExpiresAt <= now && c.SendFailedAt == null),
                await _codes.CountAsync(c => c.ExpiresAt > since && c.ExpiresAt <= now && c.VerifiedAt != null));
        });

        if (sent * 2 >= limit && _alertThrottle.TryRaise(nameof(IOtpAlert.PlatformLimitHalfUsedAsync)))
        {
            await _alert.PlatformLimitHalfUsedAsync(sent, limit);
        }

        if (total >= minSample && verified * 100 < total * minPercent &&
            _alertThrottle.TryRaise(nameof(IOtpAlert.FewCodesVerifiedAsync)))
        {
            await _alert.FewCodesVerifiedAsync(verified, total);
        }
    }

    /// <summary>The six digits of a seed. The bias of the remainder of 64 bits is far too small to matter.</summary>
    private string DeriveCode(byte[] seed)
    {
        var number = BinaryPrimitives.ReadUInt64BigEndian(HMACSHA256.HashData(DeriveKey("Nabda.Otp.Code"), seed));

        return (number % 1_000_000).ToString("D6");
    }

    private byte[] DeriveKey(string label)
    {
        return HKDF.DeriveKey(
            HashAlgorithmName.SHA256,
            Encoding.UTF8.GetBytes(_configuration.Settings.SettingEncryptionConfiguration.DefaultPassPhrase),
            OtpCode.HashLength,
            info: Encoding.UTF8.GetBytes(label));
    }

    /// <summary>
    /// A keyed hash, because six digits could be found from a plain one. The key is derived from the
    /// encryption pass phrase.
    /// </summary>
    private byte[] HashCode(Guid reference, string phone, OtpPurpose purpose, string code)
    {
        return HMACSHA256.HashData(DeriveKey("Nabda.Otp"), Encoding.UTF8.GetBytes($"{reference:N}|{phone}|{(int)purpose}|{code}"));
    }

    private Task<int> GetAsync(string setting)
    {
        return SettingManager.GetSettingValueForApplicationAsync<int>(setting);
    }

    private async Task<T> InTransactionAsync<T>(Func<Task<T>> work)
    {
        using var unitOfWork = UnitOfWorkManager.Begin(new UnitOfWorkOptions
        {
            Scope = TransactionScopeOption.RequiresNew,
            IsTransactional = true,
            IsolationLevel = System.Transactions.IsolationLevel.ReadCommitted
        });

        T result;

        // Platform data is in the host database.
        using (UnitOfWorkManager.Current.SetTenantId(null))
        {
            result = await work();
            await unitOfWork.CompleteAsync();
        }

        return result;
    }

    private static TimeSpan Max(TimeSpan first, TimeSpan second)
    {
        return first > second ? first : second;
    }

    private static int Seconds(TimeSpan time)
    {
        return (int)Math.Ceiling(time.TotalSeconds);
    }
}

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
/// Accounts are never looked at, so the answers do not tell whether a phone is registered. A service that
/// takes a code or a proof must be marked with <c>[DisableAuditing]</c>.
/// </para>
/// </remarks>
public class OtpManager : DomainService
{
    private static readonly TimeSpan Hour = TimeSpan.FromHours(1);
    private static readonly TimeSpan Day = TimeSpan.FromDays(1);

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

    /// <summary>Short, because a person is waiting for the answer.</summary>
    public TimeSpan SendTimeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Sends a new code in the current language. It commits before sending, so it must not be called in a
    /// transaction: a service that calls it needs <c>[UnitOfWork(IsDisabled = true)]</c>.
    /// </summary>
    public async Task<OtpRequestResult> RequestAsync(
        string phoneNumber,
        OtpPurpose purpose,
        string referenceId = null)
    {
        // Checked here too, before a code is saved that could not be sent.
        for (var unitOfWork = UnitOfWorkManager.Current as IUnitOfWork; unitOfWork != null; unitOfWork = unitOfWork.Outer)
        {
            if (unitOfWork.Options.IsTransactional == true)
            {
                throw new InvalidOperationException("A code cannot be requested inside a transaction.");
            }
        }

        if (!PhoneNumbers.TryNormalize(phoneNumber, out var phone))
        {
            return new OtpRequestResult(OtpRequestStatus.InvalidPhone);
        }

        var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6");
        var otp = new OtpCode
        {
            PublicId = Guid.NewGuid(),
            Phone = phone,
            Purpose = purpose,
            ReferenceId = referenceId,
            ClientIp = ClientAddresses.GetKey(_clientInfo.ClientIpAddress)
        };
        otp.CodeHash = HashCode(otp.PublicId, phone, purpose, code);
        var text = L("OtpMessage", code);

        var resend = TimeSpan.FromSeconds(await GetAsync(AppSettingNames.OtpResendSeconds));

        var wait = await InTransactionAsync(() => TryInsertAsync(otp, resend));
        if (wait > TimeSpan.Zero)
        {
            return new OtpRequestResult(OtpRequestStatus.LimitReached, ResendAfterSeconds: Seconds(wait));
        }

        var result = await SendAsync(otp, text, resend);

        try
        {
            await RaiseAlertsAsync();
        }
        catch (Exception exception)
        {
            // The code is already on its way, so the caller must get its reference.
            Logger.Warn($"OTP alerts could not be raised: {exception.GetType().Name}.");
        }

        return result;
    }

    private async Task<OtpRequestResult> SendAsync(OtpCode otp, string text, TimeSpan resend)
    {
        try
        {
            await _notifications.SendAsync(
                NotificationChannel.Sms, otp.Phone, null, text, timeout: SendTimeout);
        }
        catch (Exception exception)
        {
            // Only the type: the message of a provider error can quote the text.
            Logger.Warn($"OTP {otp.PublicId} was not sent: {exception.GetType().Name}.");
            await InTransactionAsync(async () =>
            {
                var saved = await _codes.GetAsync(otp.Id);
                saved.SendFailedAt = Clock.Now;
                return true;
            });

            return new OtpRequestResult(OtpRequestStatus.SendFailed, otp.PublicId);
        }

        return new OtpRequestResult(OtpRequestStatus.Sent, otp.PublicId, Seconds(resend));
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
            await WaitAsync(c => c.Phone == otp.Phone && c.SendFailedAt == null, resend, 1, now),
            await WaitAsync(c => c.Phone == otp.Phone, Hour, await GetAsync(AppSettingNames.OtpPerPhonePerHour), now));
        wait = Max(wait, await WaitAsync(
            c => c.Phone == otp.Phone, Day, await GetAsync(AppSettingNames.OtpPerPhonePerDay), now));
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

        wait = Max(wait, await WaitAsync(c => true, Hour, await GetAsync(AppSettingNames.OtpPlatformPerHour), now));
        wait = Max(wait, await WaitAsync(c => true, Day, await GetAsync(AppSettingNames.OtpPlatformPerDay), now));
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
                await _codes.CountAsync(c => c.CreationTime > since),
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

    /// <summary>
    /// A keyed hash, because six digits could be found from a plain one. The key is derived from the
    /// encryption pass phrase.
    /// </summary>
    private byte[] HashCode(Guid reference, string phone, OtpPurpose purpose, string code)
    {
        var key = HKDF.DeriveKey(
            HashAlgorithmName.SHA256,
            Encoding.UTF8.GetBytes(_configuration.Settings.SettingEncryptionConfiguration.DefaultPassPhrase),
            OtpCode.HashLength,
            info: Encoding.UTF8.GetBytes("Nabda.Otp"));

        return HMACSHA256.HashData(key, Encoding.UTF8.GetBytes($"{reference:N}|{phone}|{(int)purpose}|{code}"));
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

using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.Timing;
using Nabda.Locking;
using Nabda.Outbox;
using Nabda.Validation;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Mail;
using System.Threading;
using System.Threading.Tasks;
using System.Transactions;

namespace Nabda.Notifications;

/// <summary>A message could not be sent. It holds no recipient and no message text, so it can be logged.</summary>
public class NotificationException : Exception
{
    public NotificationException(string message)
        : base(message)
    {
    }
}

/// <summary>Another attempt is sending the message, so this one must not try another channel.</summary>
public class NotificationBusyException : NotificationException
{
    public NotificationBusyException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// Renders and sends notifications, and logs each one in <see cref="NotificationLog"/>.
/// </summary>
/// <remarks>
/// <para>
/// For an outbox message, the log row is saved as <see cref="NotificationStatus.Sending"/> before the
/// provider is called, and the result after it. The unique index on the message and channel lets only one
/// caller send. A row that is Sent is never sent again, and a Failed one is.
/// </para>
/// <para>
/// If the process stops between the two saves, nobody knows whether the provider got the message. The row
/// stays Sending and, after <see cref="AbandonedAfter"/>, the message is sent again. A connection that drops
/// or times out after the provider accepted leaves the row Failed, and that is sent again too. So a
/// recipient can rarely get a message twice, but it is never silently lost. Every attempt has the same
/// <see cref="NotificationMessage.Key"/>.
/// </para>
/// <para>
/// <see cref="SendToPhoneAsync"/> sends by WhatsApp, with SMS as the backup: one row per channel, and after
/// the SMS of an outbox message is started, it is not sent by WhatsApp again.
/// </para>
/// </remarks>
public class NotificationManager : DomainService
{
    /// <summary>The outbox cancels a handler after this long, so an older attempt is no longer running.</summary>
    public static readonly TimeSpan AbandonedAfter = OutboxProcessor.LeaseDuration - TimeSpan.FromMinutes(1);

    /// <summary>The longest a provider is waited for.</summary>
    public static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan[] SaveRetryDelays =
    {
        TimeSpan.FromMilliseconds(200), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3)
    };

    private readonly IRepository<NotificationTemplate> _templates;
    private readonly IRepository<NotificationLog, long> _logs;
    private readonly NotificationSenderSelector _senders;
    private readonly IAppLock _appLock;

    public NotificationManager(
        IRepository<NotificationTemplate> templates,
        IRepository<NotificationLog, long> logs,
        NotificationSenderSelector senders,
        IAppLock appLock)
    {
        _templates = templates;
        _logs = logs;
        _senders = senders;
        _appLock = appLock;
    }

    /// <returns>False if the configuration turns the channel off.</returns>
    public bool IsEnabled(NotificationChannel channel)
    {
        return _senders.IsEnabled(channel);
    }

    /// <summary>Fills the active template of the event. There is no fallback to another language.</summary>
    /// <returns>Also the values that were filled in, in the order of the body.</returns>
    public async Task<(string Subject, string Body, IReadOnlyList<TemplateValue> Values)> RenderAsync(
        string eventType,
        NotificationChannel channel,
        string language,
        IReadOnlyDictionary<string, string> values)
    {
        var template = await InTransactionAsync(() => _templates.FirstOrDefaultAsync(
                t => t.EventType == eventType && t.Channel == channel && t.Language == language && t.IsActive))
            ?? throw new NotificationException($"There is no active {channel} template for '{eventType}' in '{language}'.");

        return (
            template.Subject == null ? null : NotificationTemplateRenderer.Render(template.Subject, values),
            NotificationTemplateRenderer.Render(template.Body, values),
            NotificationTemplateRenderer.GetNames(template.Body).Select(n => new TemplateValue(n, values[n])).ToList());
    }

    public async Task<bool> WasSentAsync(long outboxMessageId, NotificationChannel channel)
    {
        return await InTransactionAsync(() => _logs.FirstOrDefaultAsync(l =>
            l.OutboxMessageId == outboxMessageId && l.Channel == channel && l.Status == NotificationStatus.Sent)) != null;
    }

    /// <returns>True if the message was sent by WhatsApp or SMS.</returns>
    public async Task<bool> WasSentToPhoneAsync(long outboxMessageId)
    {
        return (await GetPhoneLogsAsync(outboxMessageId)).Any(l => l.Status == NotificationStatus.Sent);
    }

    /// <summary>
    /// Sends by WhatsApp, and by SMS if WhatsApp refuses, does not answer in time or is disabled. It has the
    /// same rules as <see cref="SendAsync"/>. If SMS is disabled, the WhatsApp failure is thrown.
    /// </summary>
    /// <param name="body">The text of the SMS.</param>
    /// <param name="claimBackup">
    /// Called before an SMS that replaces a failed WhatsApp message. If it returns false, no SMS is sent and
    /// the WhatsApp failure is thrown.
    /// </param>
    /// <returns>The channel that sent the message.</returns>
    public async Task<NotificationChannel> SendToPhoneAsync(
        string recipient,
        string body,
        MessageTemplate template,
        long? outboxMessageId = null,
        CancellationToken cancellationToken = default,
        int? tenantId = null,
        TimeSpan? whatsAppTimeout = null,
        TimeSpan? smsTimeout = null,
        Func<Task<bool>> claimBackup = null)
    {
        var logs = outboxMessageId == null
            ? new List<NotificationLog>()
            : await GetPhoneLogsAsync(outboxMessageId.Value);

        var sent = logs.FirstOrDefault(l => l.Status == NotificationStatus.Sent);
        if (sent != null)
        {
            return sent.Channel;
        }

        if (logs.All(l => l.Channel != NotificationChannel.Sms) && _senders.IsEnabled(NotificationChannel.WhatsApp))
        {
            try
            {
                await SendAsync(NotificationChannel.WhatsApp, recipient, null, body, outboxMessageId,
                    cancellationToken, whatsAppTimeout, template, tenantId);
                return NotificationChannel.WhatsApp;
            }
            catch (NotificationException exception) when (!(exception is NotificationBusyException))
            {
                if (!_senders.IsEnabled(NotificationChannel.Sms) || (claimBackup != null && !await claimBackup()))
                {
                    throw;
                }
            }
        }

        await SendAsync(NotificationChannel.Sms, recipient, null, body, outboxMessageId,
            cancellationToken, smsTimeout, tenantId: tenantId);
        return NotificationChannel.Sms;
    }

    /// <summary>
    /// Sends an already rendered text. It must not be called in a transaction: after one commits, call it
    /// in a unit of work that is not transactional, or outside any.
    /// </summary>
    /// <param name="outboxMessageId">
    /// Set by outbox handlers, to send once per message and channel. Without it, every call sends.
    /// </param>
    /// <param name="timeout">To wait for the provider less than <see cref="SendTimeout"/>.</param>
    /// <param name="template">For WhatsApp, which does not take free text.</param>
    /// <param name="tenantId">The clinic the message is for, kept in the log.</param>
    /// <exception cref="NotificationException">The message was not sent.</exception>
    /// <exception cref="NotificationBusyException">Another caller is sending it.</exception>
    public async Task SendAsync(
        NotificationChannel channel,
        string recipient,
        string subject,
        string body,
        long? outboxMessageId = null,
        CancellationToken cancellationToken = default,
        TimeSpan? timeout = null,
        MessageTemplate template = null,
        int? tenantId = null)
    {
        // An outer unit of work keeps its transaction open while an inner one without a transaction runs.
        for (var unitOfWork = UnitOfWorkManager.Current as IUnitOfWork; unitOfWork != null; unitOfWork = unitOfWork.Outer)
        {
            if (unitOfWork.Options.IsTransactional == true)
            {
                throw new InvalidOperationException("Notifications cannot be sent inside a transaction.");
            }
        }

        var sender = _senders.Get(channel);

        string masked;
        if (channel == NotificationChannel.Email)
        {
            masked = EmailAddresses.Mask(recipient);
        }
        else if (PhoneNumbers.TryNormalize(recipient, out var phoneNumber))
        {
            recipient = phoneNumber;
            masked = PhoneNumbers.Mask(phoneNumber);
        }
        else
        {
            throw new NotificationException("The recipient is not an Egyptian mobile number.");
        }

        var log = await StartAttemptAsync(channel, sender.Provider, masked, outboxMessageId, tenantId);
        if (log == null)
        {
            return;
        }

        var key = outboxMessageId == null ? null : $"outbox-{outboxMessageId}-{channel.ToString().ToLowerInvariant()}";

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout < SendTimeout ? timeout.Value : SendTimeout);

        SendResult result;
        try
        {
            // WaitAsync also covers a provider that does not stop when the token is cancelled.
            result = await sender
                .SendAsync(new NotificationMessage(recipient, subject, body, key, template), deadline.Token)
                .WaitAsync(deadline.Token);
        }
        catch (Exception exception)
        {
            log.Status = NotificationStatus.Failed;
            await SaveAsync(log);

            cancellationToken.ThrowIfCancellationRequested();

            // Provider errors can quote the recipient or the text, so only their type goes further.
            var reason = $"{sender.Provider} could not send the {channel} message: " +
                $"{(deadline.IsCancellationRequested ? "timed out" : Describe(exception))}.";
            Logger.Warn($"{reason} Recipient {masked}.");
            throw new NotificationException(reason);
        }

        log.Status = NotificationStatus.Sent;
        log.ProviderMessageId = Truncate(result.ProviderMessageId, NotificationLog.MaxProviderMessageIdLength);
        log.Cost = result.Cost;
        await SaveSentAsync(log);

        Logger.Info($"{channel} sent with {sender.Provider} to {masked}, cost {result.Cost?.ToString() ?? "unknown"}.");
    }

    /// <returns>The row of this attempt, or null if the message has already been sent.</returns>
    private Task<NotificationLog> StartAttemptAsync(
        NotificationChannel channel,
        string provider,
        string masked,
        long? outboxMessageId,
        int? tenantId)
    {
        return InTransactionAsync(async () =>
        {
            NotificationLog log = null;
            if (outboxMessageId != null)
            {
                // So that WhatsApp and SMS attempts of one message see each other.
                if (channel != NotificationChannel.Email && _senders.IsEnabled(NotificationChannel.WhatsApp))
                {
                    await _appLock.AcquireAsync("Notification:" + outboxMessageId);
                }
                var logs = await _logs.GetAllListAsync(l => l.OutboxMessageId == outboxMessageId);
                log = logs.FirstOrDefault(l => l.Channel == channel);
                var other = channel == NotificationChannel.Email
                    ? null
                    : logs.FirstOrDefault(l => l.Channel != channel && l.Channel != NotificationChannel.Email);

                if (log?.Status == NotificationStatus.Sent || other?.Status == NotificationStatus.Sent)
                {
                    return null;
                }

                if (IsBeingSent(log) || IsBeingSent(other) ||
                    (channel == NotificationChannel.WhatsApp && other != null))
                {
                    throw new NotificationBusyException($"The {channel} message is being sent by another attempt.");
                }
            }

            var isNew = log == null;
            log ??= new NotificationLog { OutboxMessageId = outboxMessageId, Channel = channel };

            log.Provider = provider;
            log.TenantId = tenantId;
            log.MaskedPhone = Truncate(masked, NotificationLog.MaxMaskedRecipientLength);
            log.Status = NotificationStatus.Sending;
            log.AttemptedAt = Clock.Now;
            log.AttemptId = Guid.NewGuid();

            // A concurrent caller fails here, on the unique index or on the changed AttemptId.
            if (isNew)
            {
                await _logs.InsertAsync(log);
            }

            return log;
        });
    }

    private static bool IsBeingSent(NotificationLog log)
    {
        return log?.Status == NotificationStatus.Sending && log.AttemptedAt > Clock.Now - AbandonedAfter;
    }

    private Task<List<NotificationLog>> GetPhoneLogsAsync(long outboxMessageId)
    {
        return InTransactionAsync(() => _logs.GetAllListAsync(
            l => l.OutboxMessageId == outboxMessageId && l.Channel != NotificationChannel.Email));
    }

    /// <summary>Tries again after an error, because a row that stays Sending is sent a second time.</summary>
    private async Task SaveSentAsync(NotificationLog log)
    {
        foreach (var delay in SaveRetryDelays)
        {
            try
            {
                await SaveAsync(log);
                return;
            }
            catch (Exception exception)
            {
                Logger.Warn($"Could not save that notification {log.Id} was sent: {exception.GetType().Name}. Retrying.");
                await Task.Delay(delay);
            }
        }

        await SaveAsync(log);
    }

    private Task SaveAsync(NotificationLog log)
    {
        return InTransactionAsync(() => _logs.UpdateAsync(log));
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

    private static string Describe(Exception exception)
    {
        // Ours hold no recipient and no text, so their message can be passed on.
        if (exception is NotificationException)
        {
            return exception.Message.TrimEnd('.');
        }

        var description = exception.GetType().Name;

        if (exception is SmtpException smtpException)
        {
            description += $" ({smtpException.StatusCode})";
        }

        return exception.InnerException == null
            ? description
            : $"{description}, {exception.InnerException.GetType().Name}";
    }

    private static string Truncate(string value, int maxLength)
    {
        return value == null || value.Length <= maxLength ? value : value.Substring(0, maxLength);
    }
}

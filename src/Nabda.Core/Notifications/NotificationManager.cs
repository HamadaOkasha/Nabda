using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.Timing;
using Nabda.Outbox;
using Nabda.Validation;
using System;
using System.Collections.Generic;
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

    public NotificationManager(
        IRepository<NotificationTemplate> templates,
        IRepository<NotificationLog, long> logs,
        NotificationSenderSelector senders)
    {
        _templates = templates;
        _logs = logs;
        _senders = senders;
    }

    /// <summary>Fills the active template of the event. There is no fallback to another language.</summary>
    public async Task<(string Subject, string Body)> RenderAsync(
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
            NotificationTemplateRenderer.Render(template.Body, values));
    }

    public async Task<bool> WasSentAsync(long outboxMessageId, NotificationChannel channel)
    {
        return await InTransactionAsync(() => _logs.FirstOrDefaultAsync(l =>
            l.OutboxMessageId == outboxMessageId && l.Channel == channel && l.Status == NotificationStatus.Sent)) != null;
    }

    /// <summary>
    /// Sends an already rendered text. It must not be called in a transaction: after one commits, call it
    /// in a unit of work that is not transactional, or outside any.
    /// </summary>
    /// <param name="outboxMessageId">
    /// Set by outbox handlers, to send once per message and channel. Without it, every call sends.
    /// </param>
    /// <param name="timeout">To wait for the provider less than <see cref="SendTimeout"/>.</param>
    /// <exception cref="NotificationException">The message was not sent, or another caller is sending it.</exception>
    public async Task SendAsync(
        NotificationChannel channel,
        string recipient,
        string subject,
        string body,
        long? outboxMessageId = null,
        CancellationToken cancellationToken = default,
        TimeSpan? timeout = null)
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

        var log = await StartAttemptAsync(channel, sender.Provider, masked, outboxMessageId);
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
                .SendAsync(new NotificationMessage(recipient, subject, body, key), deadline.Token)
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
        long? outboxMessageId)
    {
        return InTransactionAsync(async () =>
        {
            var log = outboxMessageId == null
                ? null
                : await _logs.FirstOrDefaultAsync(l => l.OutboxMessageId == outboxMessageId && l.Channel == channel);

            if (log?.Status == NotificationStatus.Sent)
            {
                return null;
            }

            if (log?.Status == NotificationStatus.Sending && log.AttemptedAt > Clock.Now - AbandonedAfter)
            {
                throw new NotificationException($"The {channel} message is being sent by another attempt.");
            }

            var isNew = log == null;
            log ??= new NotificationLog { OutboxMessageId = outboxMessageId, Channel = channel };

            log.Provider = provider;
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

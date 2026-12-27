using Abp;
using Abp.Net.Mail.Smtp;
using System;
using System.Net.Mail;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Nabda.Notifications;

/// <summary>
/// Email over SMTP with ABP's SMTP client. TLS is STARTTLS (usually port 587): the send fails if the
/// server does not offer it. Implicit TLS (port 465) is not supported.
/// </summary>
public class SmtpNotificationSender : INotificationSender
{
    private readonly NotificationSettings _settings;

    public SmtpNotificationSender(NotificationSettings settings)
    {
        _settings = settings;
    }

    public NotificationChannel Channel => NotificationChannel.Email;

    public string Provider => "Smtp";

    public void EnsureConfigured()
    {
        var smtp = _settings.Smtp;

        if (string.IsNullOrWhiteSpace(smtp.Host) || string.IsNullOrWhiteSpace(smtp.DefaultFromAddress))
        {
            throw new AbpInitializationException(
                "Configuration values 'Notifications:Email:Smtp:Host' and 'FromAddress' are needed by the Smtp provider.");
        }

        if (!smtp.EnableSsl && !_settings.IsDevelopment)
        {
            throw new AbpInitializationException(
                "Configuration value 'Notifications:Email:Smtp:EnableSsl' can be false only in Development.");
        }
    }

    public async Task<SendResult> SendAsync(NotificationMessage message, CancellationToken cancellationToken)
    {
        EnsureConfigured();

        var smtp = _settings.Smtp;
        // A repeated send has the same Message-ID.
        var messageId = $"<{message.Key ?? Guid.NewGuid().ToString("N")}@nabda>";

        using var client = new SmtpEmailSender(smtp).BuildClient();
        using var mail = new MailMessage(
            new MailAddress(smtp.DefaultFromAddress, smtp.DefaultFromDisplayName),
            new MailAddress(message.Recipient))
        {
            Subject = message.Subject,
            SubjectEncoding = Encoding.UTF8,
            Body = message.Body,
            BodyEncoding = Encoding.UTF8
        };
        mail.Headers.Add("Message-ID", messageId);

        await client.SendMailAsync(mail, cancellationToken);

        return new SendResult(messageId, null);
    }
}

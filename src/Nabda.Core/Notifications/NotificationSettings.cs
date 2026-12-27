using Abp.Net.Mail.Smtp;
using Microsoft.Extensions.Configuration;

namespace Nabda.Notifications;

/// <summary>
/// The <c>Notifications</c> section of the configuration. The application that sends registers one.
/// </summary>
public class NotificationSettings
{
    public bool IsDevelopment { get; set; }

    public string SmsProvider { get; set; }

    public string EmailProvider { get; set; }

    public string WhatsAppProvider { get; set; }

    public SmtpSettings Smtp { get; set; } = new();

    public static NotificationSettings Read(IConfiguration configuration, bool isDevelopment)
    {
        var smtp = configuration.GetSection("Notifications:Email:Smtp");

        return new NotificationSettings
        {
            IsDevelopment = isDevelopment,
            SmsProvider = configuration["Notifications:Sms:Provider"],
            EmailProvider = configuration["Notifications:Email:Provider"],
            WhatsAppProvider = configuration["Notifications:WhatsApp:Provider"],
            Smtp = new SmtpSettings
            {
                Host = smtp["Host"],
                Port = int.TryParse(smtp["Port"], out var port) ? port : 587,
                UserName = smtp["UserName"],
                Password = smtp["Password"],
                DefaultFromAddress = smtp["FromAddress"],
                DefaultFromDisplayName = smtp["FromName"],
                // Only an explicit "false" turns TLS off.
                EnableSsl = !bool.TryParse(smtp["EnableSsl"], out var enableSsl) || enableSsl
            }
        };
    }
}

/// <summary>Given to ABP's SMTP client, in place of the settings ABP keeps in the database.</summary>
public class SmtpSettings : ISmtpEmailSenderConfiguration
{
    public string Host { get; set; }

    public int Port { get; set; } = 587;

    public string UserName { get; set; }

    public string Password { get; set; }

    public string Domain { get; set; }

    public bool EnableSsl { get; set; } = true;

    public bool UseDefaultCredentials { get; set; }

    public string DefaultFromAddress { get; set; }

    public string DefaultFromDisplayName { get; set; }
}

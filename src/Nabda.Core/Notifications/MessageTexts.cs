using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Localization;
using Nabda.Bookings;
using Nabda.Doctors;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Notifications;

/// <summary>
/// The texts of the SMS messages to patients and doctors. Each has a default in the language files, and platform staff can
/// replace it: that text is a <see cref="NotificationTemplate"/> with the name of the default. The WhatsApp texts are
/// approved at the provider, and the text of a code never changes.
/// </summary>
public class MessageTexts : DomainService
{
    public const string PasswordChanged = "PasswordChangedMessage";

    public static readonly IReadOnlyList<string> Names = Enum.GetNames<PatientMessage>().Select(m => $"PatientMessage_{m}")
        .Concat(Enum.GetNames<DoctorMessage>().Select(m => $"DoctorMessage_{m}"))
        .Append(PasswordChanged)
        .ToList();

    private readonly IRepository<NotificationTemplate> _templates;

    public MessageTexts(IRepository<NotificationTemplate> templates)
    {
        _templates = templates;
    }

    /// <summary>With placeholders such as {0}. Call it in a unit of work.</summary>
    public async Task<string> GetAsync(string name, CultureInfo culture)
    {
        var language = culture.TwoLetterISOLanguageName;
        var template = await _templates.FirstOrDefaultAsync(t =>
            t.EventType == name && t.Channel == NotificationChannel.Sms && t.Language == language && t.IsActive);

        return template?.Body ?? GetDefault(name, culture);
    }

    public string GetDefault(string name, CultureInfo culture)
    {
        return LocalizationManager.GetString(NabdaConsts.LocalizationSourceName, name, culture);
    }
}

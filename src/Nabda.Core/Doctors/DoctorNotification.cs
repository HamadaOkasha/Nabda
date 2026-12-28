using Abp.Configuration;
using Abp.Dependency;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.Localization;
using Nabda.Authorization.Users;
using Nabda.Notifications;
using Nabda.Outbox;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Nabda.Doctors;

public enum DoctorMessage : byte
{
    LicenseAccepted = 1,
    LicenseRejected = 2,
    DocumentAccepted = 3,
    DocumentRejected = 4,
    ProfileChangeAccepted = 5,
    ProfileChangeRejected = 6,
    DocumentExpiring = 7,
    DocumentExpired = 8,
    ClinicReady = 9,
    DoctorApproved = 10,
    SubscriptionRenewed = 11,
    SubscriptionEnding = 12,
    SubscriptionEnded = 13,
    PaymentRejected = 14,
    FinallyRejected = 15,
    PaymentReturned = 16
}

/// <summary>
/// Tells a doctor about their application and documents. The reason of a rejection stays in the portal: the message
/// only says to look there.
/// </summary>
public class DoctorNotification : IOutboxHandler, ITransientDependency
{
    public const string Type = "DoctorMessage";

    private readonly IRepository<Doctor> _doctors;
    private readonly IRepository<User, long> _users;
    private readonly NotificationManager _notifications;
    private readonly ILocalizationManager _localization;
    private readonly MessageTexts _texts;
    private readonly ISettingManager _settings;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public record Payload(
        int DoctorId, DoctorMessage Message, DocumentType? DocumentType = null, DateOnly? Date = null);

    public DoctorNotification(
        IRepository<Doctor> doctors,
        IRepository<User, long> users,
        NotificationManager notifications,
        ILocalizationManager localization,
        MessageTexts texts,
        ISettingManager settings,
        IUnitOfWorkManager unitOfWorkManager)
    {
        _doctors = doctors;
        _users = users;
        _notifications = notifications;
        _localization = localization;
        _texts = texts;
        _settings = settings;
        _unitOfWorkManager = unitOfWorkManager;
    }

    public string EventType => Type;

    public async Task HandleAsync(long messageId, string payloadJson, CancellationToken cancellationToken)
    {
        if (await _notifications.WasSentToPhoneAsync(messageId))
        {
            return;
        }

        var payload = JsonSerializer.Deserialize<Payload>(payloadJson);
        var doctor = await _doctors.FirstOrDefaultAsync(payload.DoctorId);
        User user = null;
        if (doctor != null)
        {
            // After payment the account belongs to the clinic
            using (_unitOfWorkManager.Current.SetTenantId(doctor.TenantId))
            {
                user = await _users.FirstOrDefaultAsync(doctor.UserId);
            }
        }

        // The account can be gone by now.
        if (user?.PhoneNumber == null)
        {
            return;
        }

        var language = await _settings.GetSettingValueForUserAsync(
            LocalizationSettingNames.DefaultLanguage, user.TenantId, user.Id);
        var culture = CultureInfo.GetCultureInfo(string.IsNullOrEmpty(language) ? "ar" : language);
        var values = new List<TemplateValue>();
        if (payload.DocumentType != null)
        {
            values.Add(new TemplateValue("document", GetText($"DocumentType_{payload.DocumentType}", culture)));
        }

        if (payload.Date != null)
        {
            values.Add(new TemplateValue(
                "date", payload.Date.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        }

        var text = string.Format(
            culture, await _texts.GetAsync($"DoctorMessage_{payload.Message}", culture), values.ConvertAll(v => (object)v.Value).ToArray());

        await _notifications.SendToPhoneAsync(
            user.PhoneNumber,
            text,
            new MessageTemplate("Doctor" + payload.Message, culture.Name, values),
            messageId,
            cancellationToken,
            doctor.TenantId);
    }

    private string GetText(string name, CultureInfo culture)
    {
        return _localization.GetString(NabdaConsts.LocalizationSourceName, name, culture);
    }
}

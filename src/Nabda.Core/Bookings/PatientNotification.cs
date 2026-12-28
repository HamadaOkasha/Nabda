using Abp.Dependency;
using Abp.Domain.Repositories;
using Abp.Localization;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Absences;
using Nabda.Doctors;
using Nabda.Notifications;
using Nabda.Outbox;
using Nabda.Patients;
using Nabda.PublicPages;
using Nabda.Scheduling;
using Nabda.Timing;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Nabda.Bookings;

public enum PatientMessage : byte
{
    /// <summary>The clinic has to approve it.</summary>
    Received = 1,
    Confirmed = 2,
    CancelledByPatient = 3,
    Rescheduled = 4,
    CancelledByClinic = 5,
    Reminder = 6,
    PaymentRejected = 7,

    /// <summary>The clinic received less than the deposit.</summary>
    DepositIncomplete = 8,

    /// <summary>The doctor will not be there. The patient chooses another time or a refund.</summary>
    DoctorAway = 9
}

/// <summary>
/// Tells a patient about their appointment. Messages are read on lock screens and pass through providers, so they never
/// name the specialty, the service or the branch, whose name often says it.
/// </summary>
public class PatientNotification : IOutboxHandler, ITransientDependency
{
    public const string Type = "PatientMessage";

    private readonly IRepository<Appointment, long> _appointments;
    private readonly IRepository<ScheduleSession> _sessions;
    private readonly IRepository<TenantPatient, long> _tenantPatients;
    private readonly IRepository<Patient, long> _patients;
    private readonly IRepository<Doctor> _doctors;
    private readonly NotificationManager _notifications;
    private readonly ILocalizationManager _localization;
    private readonly MessageTexts _texts;
    private readonly PublicSiteAddress _site;
    private readonly AbsenceRecords _absences;

    public record Payload(long AppointmentId, PatientMessage Message);

    public PatientNotification(
        IRepository<Appointment, long> appointments,
        IRepository<ScheduleSession> sessions,
        IRepository<TenantPatient, long> tenantPatients,
        IRepository<Patient, long> patients,
        IRepository<Doctor> doctors,
        NotificationManager notifications,
        ILocalizationManager localization,
        MessageTexts texts,
        PublicSiteAddress site,
        AbsenceRecords absences)
    {
        _appointments = appointments;
        _sessions = sessions;
        _tenantPatients = tenantPatients;
        _patients = patients;
        _doctors = doctors;
        _notifications = notifications;
        _localization = localization;
        _texts = texts;
        _site = site;
        _absences = absences;
    }

    public string EventType => Type;

    public async Task HandleAsync(long messageId, string payloadJson, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<Payload>(payloadJson);
        if (await _notifications.WasSentToPhoneAsync(messageId))
        {
            await RecordAsync(payload);
            return;
        }

        var appointment = await (await _appointments.GetAllAsync()).AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == payload.AppointmentId, cancellationToken);

        // Cancelled since: a message that says otherwise would send them to the clinic
        if (appointment == null ||
            payload.Message is not (PatientMessage.CancelledByPatient or PatientMessage.CancelledByClinic) &&
            !Appointment.OpenStatuses.Contains(appointment.Status))
        {
            return;
        }

        // It can be sent long after it was written, when a fault has been repaired
        var isTrue = payload.Message switch
        {
            PatientMessage.Received => appointment.Status == AppointmentStatus.Pending && !IsPast(appointment),
            PatientMessage.Confirmed or PatientMessage.Reminder =>
                appointment.Status == AppointmentStatus.Confirmed && !IsPast(appointment),
            PatientMessage.Rescheduled => !IsPast(appointment),
            // Also after its time: the patient still has to choose
            PatientMessage.DoctorAway => appointment.Status == AppointmentStatus.ReschedulingPending,
            _ => true
        };
        if (!isTrue)
        {
            return;
        }

        var patientId = (await _tenantPatients.GetAsync(appointment.TenantPatientId)).PatientId;
        var phone = (await _patients.GetAsync(patientId)).Phone;
        var doctor = await _doctors.GetAsync(appointment.DoctorId);
        var language = CultureInfo.GetCultureInfo(appointment.Language);
        var values = new List<TemplateValue>
        {
            new("number", appointment.Number),
            new("doctor", doctor.FullName),
            new("date", FormatDate(appointment.LocalDate, appointment.Language)),
            new("time", await GetTimeAsync(appointment, language)),
            new("link", _site.Root + PublicSiteAddress.TrackingPath(appointment.Language))
        };

        await _notifications.SendToPhoneAsync(
            phone,
            string.Format(language, await _texts.GetAsync($"PatientMessage_{payload.Message}", language),
                values.Select(v => (object)v.Value).ToArray()),
            new MessageTemplate("Patient" + payload.Message, appointment.Language, values),
            messageId,
            cancellationToken,
            appointment.TenantId);
        await RecordAsync(payload);
    }

    private Task RecordAsync(Payload payload)
    {
        return payload.Message == PatientMessage.DoctorAway
            ? _absences.SetNotifiedAsync(payload.AppointmentId, Clock.Now)
            : Task.CompletedTask;
    }

    private static bool IsPast(Appointment appointment)
    {
        return appointment.StartUtc != null
            ? appointment.StartUtc <= Clock.Now
            : appointment.LocalDate < EgyptTime.Today(Clock.Now);
    }

    private async Task<string> GetTimeAsync(Appointment appointment, CultureInfo language)
    {
        if (appointment.StartTime != null)
        {
            return string.Format(
                GetText("PatientMessageAt", language), FormatTime(appointment.StartTime.Value, appointment.Language));
        }

        var session = await _sessions.FirstOrDefaultAsync(appointment.ScheduleSessionId);

        return session == null
            ? ""
            : string.Format(GetText("PatientMessageFrom", language), FormatTime(session.StartTime, appointment.Language));
    }

    private static string FormatDate(DateOnly date, string language)
    {
        return date.ToString("dddd d MMMM", FormattingCulture(language));
    }

    private static string FormatTime(TimeOnly time, string language)
    {
        return time.ToString("h:mm tt", FormattingCulture(language));
    }

    private static CultureInfo FormattingCulture(string language)
    {
        return CultureInfo.GetCultureInfo(language == "ar" ? "ar-EG" : "en-GB");
    }

    private string GetText(string name, CultureInfo culture)
    {
        return _localization.GetString(NabdaConsts.LocalizationSourceName, name, culture);
    }
}

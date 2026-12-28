using Abp;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Users;
using Nabda.Bookings;
using Nabda.Doctors;
using Nabda.Outbox;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Nabda.Notifications;

/// <summary>
/// Tells the staff of a clinic what a patient did, and platform staff what waits for them. Only in the portal, so it costs
/// nothing.
/// </summary>
public class StaffNotice : IOutboxHandler
{
    public const string Type = "StaffNotice";

    private readonly IRepository<Appointment, long> _appointments;
    private readonly IRepository<Doctor> _doctors;
    private readonly IRepository<DoctorApplication> _applications;
    private readonly IRepository<User, long> _users;
    private readonly UserNotices _notices;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    /// <param name="AppointmentId">For the staff of its clinic.</param>
    /// <param name="DoctorId">For platform staff.</param>
    public record Payload(string Name, long? AppointmentId = null, int? DoctorId = null);

    public StaffNotice(
        IRepository<Appointment, long> appointments,
        IRepository<Doctor> doctors,
        IRepository<DoctorApplication> applications,
        IRepository<User, long> users,
        UserNotices notices,
        IUnitOfWorkManager unitOfWorkManager)
    {
        _appointments = appointments;
        _doctors = doctors;
        _applications = applications;
        _users = users;
        _notices = notices;
        _unitOfWorkManager = unitOfWorkManager;
    }

    public string EventType => Type;

    public async Task HandleAsync(long messageId, string payloadJson, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<Payload>(payloadJson);
        if (payload.AppointmentId != null)
        {
            await TellClinicAsync(messageId, payload.Name, payload.AppointmentId.Value);
            return;
        }

        using (_unitOfWorkManager.Current.SetTenantId(null))
        {
            var doctor = await _doctors.GetAsync(payload.DoctorId.Value);
            var applicationId = await (await _applications.GetAllAsync())
                .Where(a => a.DoctorId == doctor.Id).OrderByDescending(a => a.Id).Select(a => a.Id)
                .FirstAsync(cancellationToken);
            await SendAsync(messageId, payload.Name, Notices.OfPlatform[payload.Name], null,
                new NoticeData(Doctor: doctor.FullName, TargetId: applicationId), UserType.PlatformStaff);
        }
    }

    private async Task TellClinicAsync(long messageId, string name, long appointmentId)
    {
        var appointment = await _appointments.GetAsync(appointmentId);
        if (name == Notices.CancelledByPatient &&
            await (await _appointments.GetAllAsync()).Where(Appointment.OwesRefund).AnyAsync(a => a.Id == appointmentId))
        {
            name = Notices.CancelledWithRefund;
        }

        await SendAsync(messageId, name, Notices.OfClinic[name], appointment.TenantId,
            new NoticeData(appointment.Number, appointment.LocalDate, appointment.StartTime, TargetId: appointment.Id),
            UserType.Doctor, UserType.Receptionist);
    }

    private async Task SendAsync(
        long messageId, string name, IReadOnlyCollection<NoticeKind> kinds, int? tenantId, NoticeData data,
        params UserType[] types)
    {
        var allowed = new List<long>();
        foreach (var id in await (await _users.GetAllAsync())
                     .Where(u => u.TenantId == tenantId && u.IsActive && types.Contains(u.UserType)).Select(u => u.Id).ToListAsync())
        {
            if (await _notices.FindKindAsync(new UserIdentifier(tenantId, id), kinds) != null)
            {
                allowed.Add(id);
            }
        }

        await _notices.SendAsync(messageId, name, tenantId, allowed, data);
    }
}

using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Timing;
using Nabda.Authorization;
using Nabda.Bookings.Dto;
using Nabda.Doctors;
using Nabda.Scheduling;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Bookings;

/// <summary>
/// The free times for the reception, and a preview for a doctor who has not paid yet: <see cref="DoctorAccess"/> says
/// who. Patients get theirs elsewhere, without the reasons.
/// </summary>
[AbpAuthorize]
public class AvailabilityAppService : NabdaAppServiceBase, IAvailabilityAppService
{
    private readonly AvailabilityManager _availability;
    private readonly BookingEligibility _eligibility;
    private readonly DoctorAccess _doctorAccess;
    private readonly IRepository<Appointment, long> _appointments;

    public AvailabilityAppService(
        AvailabilityManager availability,
        BookingEligibility eligibility,
        DoctorAccess doctorAccess,
        IRepository<Appointment, long> appointments)
    {
        _availability = availability;
        _eligibility = eligibility;
        _doctorAccess = doctorAccess;
        _appointments = appointments;
    }

    public async Task<AvailabilityDto> GetAsync(GetAvailabilityDto input)
    {
        var doctorId = await _doctorAccess.CheckAsync(
            PermissionNames.Clinic_Schedule, PermissionNames.Clinic_Appointments_Create,
            PermissionNames.Clinic_Appointments_Edit);
        var now = Clock.Now;
        var moved = input.MovedAppointmentId == null
            ? null
            : await _appointments.GetAsync(input.MovedAppointmentId.Value);

        var slots = await _availability.GetAsync(new AvailabilityQuery(
            doctorId, input.BranchId, input.ServiceId, input.From.Value, input.To.Value, input.Channel, now,
            WithoutAppointmentId: input.MovedAppointmentId, OriginalAppointmentId: moved == null ? input.OriginalAppointmentId : moved.OriginalAppointmentId));

        return new AvailabilityDto
        {
            NotBookableReason = await _eligibility.GetReasonAsync(doctorId, input.Channel, now),
            Slots = slots.Where(s => !IsCurrentTime(s, moved)).Select(s => new SlotDto
            {
                Date = s.Date,
                ScheduleSessionId = s.ScheduleSessionId,
                SessionDate = s.SessionDate,
                StartTime = s.StartTime,
                StartUtc = s.StartUtc,
                Reason = s.Reason
            }).ToList()
        };
    }

    /// <summary>Moving it to where it is changes nothing, unless it had lost that time.</summary>
    private static bool IsCurrentTime(Slot slot, Appointment moved)
    {
        return moved != null && moved.Status != AppointmentStatus.ReschedulingPending &&
               slot.ScheduleSessionId == moved.ScheduleSessionId && slot.SessionDate == moved.SessionDate &&
               slot.StartUtc == moved.StartUtc;
    }
}

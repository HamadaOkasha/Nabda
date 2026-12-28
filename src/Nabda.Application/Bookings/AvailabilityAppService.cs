using Abp.Authorization;
using Abp.Timing;
using Nabda.Authorization;
using Nabda.Bookings.Dto;
using Nabda.Doctors;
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

    public AvailabilityAppService(
        AvailabilityManager availability, BookingEligibility eligibility, DoctorAccess doctorAccess)
    {
        _availability = availability;
        _eligibility = eligibility;
        _doctorAccess = doctorAccess;
    }

    public async Task<AvailabilityDto> GetAsync(GetAvailabilityDto input)
    {
        var doctorId = await _doctorAccess.CheckAsync(
            PermissionNames.Clinic_Schedule, PermissionNames.Clinic_Appointments_Create,
            PermissionNames.Clinic_Appointments_Edit);
        var now = Clock.Now;
        var slots = await _availability.GetAsync(new AvailabilityQuery(
            doctorId, input.BranchId, input.ServiceId, input.From.Value, input.To.Value, input.Channel, now));

        return new AvailabilityDto
        {
            NotBookableReason = await _eligibility.GetReasonAsync(doctorId, input.Channel, now),
            Slots = slots.Select(s => new SlotDto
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
}

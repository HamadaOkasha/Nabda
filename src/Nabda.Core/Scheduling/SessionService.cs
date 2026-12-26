using Abp.Domain.Entities;
using Abp.Domain.Entities.Auditing;

namespace Nabda.Scheduling;

/// <summary>Limits a session to some services.</summary>
public class SessionService : FullAuditedEntity<int>, IMayHaveTenant
{
    public int? TenantId { get; set; }

    public int OwnerDoctorId { get; set; }

    public int ScheduleSessionId { get; set; }

    public int ServiceId { get; set; }
}

using Abp.Domain.Entities.Auditing;
using Nabda.Data;

namespace Nabda.Scheduling;

/// <summary>Limits a session to some services.</summary>
public class SessionService : FullAuditedEntity<int>, IHasOwnerDoctor
{
    public int? TenantId { get; set; }

    public int OwnerDoctorId { get; set; }

    public int ScheduleSessionId { get; set; }

    public int ServiceId { get; set; }
}

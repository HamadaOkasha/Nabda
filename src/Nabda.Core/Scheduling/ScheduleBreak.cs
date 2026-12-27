using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System;

namespace Nabda.Scheduling;

public class ScheduleBreak : FullAuditedEntity<int>, IHasOwnerDoctor
{
    public int? TenantId { get; set; }

    public int OwnerDoctorId { get; set; }

    public int ScheduleSessionId { get; set; }

    public TimeOnly StartTime { get; set; }

    public TimeOnly EndTime { get; set; }
}

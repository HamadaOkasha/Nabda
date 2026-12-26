using Abp.Domain.Entities;
using Abp.Domain.Entities.Auditing;
using System;

namespace Nabda.Scheduling;

public class ScheduleBreak : FullAuditedEntity<int>, IMayHaveTenant
{
    public int? TenantId { get; set; }

    public int OwnerDoctorId { get; set; }

    public int ScheduleSessionId { get; set; }

    public TimeOnly StartTime { get; set; }

    public TimeOnly EndTime { get; set; }
}

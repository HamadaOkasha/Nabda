using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Absences;

/// <summary>
/// The doctor cannot be there from one moment to another. Nothing can be booked in it, and every appointment in it has
/// an <see cref="EmergencyClosureAppointment"/>. It is never deleted.
/// </summary>
public class EmergencyClosureEvent : CreationAuditedEntity<int>, IClinicData
{
    public const int MaxReasonLength = 500;
    public const int MaxDays = 90;

    public int TenantId { get; set; }

    /// <summary>For the doctor only: patients and receptionists do not see it.</summary>
    [Required]
    [StringLength(MaxReasonLength)]
    public string Reason { get; set; }

    public DateTime StartUtc { get; set; }

    public DateTime EndUtc { get; set; }

    /// <summary>As it was recorded, if the doctor came back earlier.</summary>
    public DateTime OriginalEndUtc { get; set; }

    /// <summary>When it was made shorter or cancelled.</summary>
    public DateTime? ChangedAt { get; set; }

    public long? ChangedByUserId { get; set; }

    /// <summary>It ended before it began.</summary>
    public bool IsCancelled { get; set; }
}

/// <summary>What an absence is about: a branch, or one session of the week. Without any it is about everything.</summary>
public class EmergencyClosureTarget : CreationAuditedEntity<int>, IClinicData, IAppendOnly
{
    public int TenantId { get; set; }

    public int EventId { get; set; }

    public int? BranchId { get; set; }

    public int? ScheduleSessionId { get; set; }
}

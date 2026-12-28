using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using Nabda.Services;
using System;

namespace Nabda.FollowUps;

/// <summary>
/// What a completed visit gives its patient: a copy of the policy of that day, which later changes do not touch. Every
/// follow-up belongs to this first visit. A completed follow-up gives nothing itself.
/// </summary>
public class FollowUpEntitlement : CreationAuditedEntity<long>, IClinicData, IAppendOnly
{
    public int TenantId { get; set; }

    public long OriginalAppointmentId { get; set; }

    public int ServiceId { get; set; }

    /// <summary>In Egypt.</summary>
    public DateOnly CompletedOn { get; set; }

    /// <summary>The last day of a follow-up, unless the doctor recommended a later one.</summary>
    public DateOnly ValidUntil { get; set; }

    public int MaxCount { get; set; }

    public decimal Price { get; set; }

    public int DurationMinutes { get; set; }

    public int BufferMinutes { get; set; }

    public PaymentPolicy PaymentPolicy { get; set; }

    public decimal? DepositAmount { get; set; }
}

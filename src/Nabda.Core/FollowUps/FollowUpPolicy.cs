using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using Nabda.Services;

namespace Nabda.FollowUps;

/// <summary>
/// What a patient may come back for after a visit of a service, one row per service: <c>Id</c> is the service's ID
/// (column ServiceId) and the caller sets it. It counts for visits that are completed from now on: see
/// <see cref="FollowUpEntitlement"/>. A row is never deleted, because its key could not be used again.
/// </summary>
public class FollowUpPolicy : FullAuditedEntity, IHasOwnerDoctor
{
    public const int MaxFollowUps = 20;
    public const int MaxValidityDays = 365;

    public int? TenantId { get; set; }

    public int OwnerDoctorId { get; set; }

    public bool IsEnabled { get; set; }

    /// <summary>For each visit.</summary>
    public int MaxCount { get; set; }

    /// <summary>After the day of the visit.</summary>
    public int ValidityDays { get; set; }

    /// <summary>Of each follow-up, in Egyptian pounds.</summary>
    public decimal Price { get; set; }

    public int DurationMinutes { get; set; }

    public PaymentPolicy PaymentPolicy { get; set; }

    public decimal? DepositAmount { get; set; }

    public bool NeedsApproval { get; set; }

    public bool OnlineBookingEnabled { get; set; }
}

/// <summary>Where the follow-ups of a service can take place. Without any row: in every branch of the doctor.</summary>
public class FollowUpPolicyBranch : FullAuditedEntity, IHasOwnerDoctor
{
    public int? TenantId { get; set; }

    public int OwnerDoctorId { get; set; }

    public int ServiceId { get; set; }

    public int BranchId { get; set; }
}

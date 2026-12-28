using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Services;

public enum Gender : byte
{
    Male = 1,
    Female = 2
}

/// <summary>
/// What a procedure asks of the patient, one row per service: <c>Id</c> is the service's ID (column ServiceId) and the
/// caller sets it. See <see cref="ProcedureRules"/>. A row is never deleted, because its key could not be used again.
/// </summary>
public class ProcedureRequirement : FullAuditedEntity, IHasOwnerDoctor
{
    public const int MaxTextLength = 1000;
    public const int MaxGenderReasonLength = 250;

    /// <summary>In whole years, for the patient and for both limits.</summary>
    public const int MaxPatientAge = 120;

    public int? TenantId { get; set; }

    public int OwnerDoctorId { get; set; }

    public int? MinAge { get; set; }

    public int? MaxAge { get; set; }

    /// <summary>Null means anyone.</summary>
    public Gender? Gender { get; set; }

    [StringLength(MaxGenderReasonLength)]
    public string GenderReason { get; set; }

    public bool ReferralRequired { get; set; }

    [StringLength(MaxTextLength)]
    public string Preparation { get; set; }

    [StringLength(MaxTextLength)]
    public string RequiredDocuments { get; set; }

    [StringLength(MaxTextLength)]
    public string RequiredTests { get; set; }
}

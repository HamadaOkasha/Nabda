using System.ComponentModel.DataAnnotations;

namespace Nabda.Services.Dto;

/// <summary>Whom a procedure is for and what it needs. Patients read it before they book.</summary>
public class ProcedureRequirementDto
{
    /// <summary>In whole years, as <see cref="MaxAge"/>, which is included.</summary>
    [Range(0, ProcedureRequirement.MaxPatientAge)]
    public int? MinAge { get; set; }

    [Range(0, ProcedureRequirement.MaxPatientAge)]
    public int? MaxAge { get; set; }

    /// <summary>Null means anyone.</summary>
    [EnumDataType(typeof(Gender))]
    public Gender? Gender { get; set; }

    /// <summary>The medical reason. Required with a gender.</summary>
    [StringLength(ProcedureRequirement.MaxGenderReasonLength)]
    public string GenderReason { get; set; }

    public bool ReferralRequired { get; set; }

    [StringLength(ProcedureRequirement.MaxTextLength)]
    public string Preparation { get; set; }

    [StringLength(ProcedureRequirement.MaxTextLength)]
    public string RequiredDocuments { get; set; }

    [StringLength(ProcedureRequirement.MaxTextLength)]
    public string RequiredTests { get; set; }

    public static ProcedureRequirementDto Of(ProcedureDetails details)
    {
        return details == null ? null : new ProcedureRequirementDto
        {
            MinAge = details.MinAge,
            MaxAge = details.MaxAge,
            Gender = details.Gender,
            GenderReason = details.GenderReason,
            ReferralRequired = details.ReferralRequired,
            Preparation = details.Preparation,
            RequiredDocuments = details.RequiredDocuments,
            RequiredTests = details.RequiredTests
        };
    }

    public ProcedureDetails ToDetails()
    {
        return new ProcedureDetails(
            MinAge, MaxAge, Gender, GenderReason, ReferralRequired, Preparation, RequiredDocuments, RequiredTests);
    }
}

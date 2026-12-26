using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using Nabda.Geography;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Branches;

/// <summary>Why a branch is not active: the doctor's own choice, or the limit of the plan.</summary>
public enum BranchInactiveReason : byte
{
    Doctor = 1,
    PlanLimit = 2
}

public class Branch : FullAuditedEntity, IHasOwnerDoctor
{
    public const int MaxNameLength = 128;
    public const int MaxAddressLength = 500;
    public const int MaxPhoneLength = 20;

    public int? TenantId { get; set; }

    public int OwnerDoctorId { get; set; }

    [Required]
    [StringLength(MaxNameLength)]
    public string Name { get; set; }

    [Required]
    [StringLength(MaxAddressLength)]
    public string Address { get; set; }

    public int GeoUnitId { get; set; }

    public decimal? Latitude { get; set; }

    public decimal? Longitude { get; set; }

    /// <summary>In international format.</summary>
    [StringLength(MaxPhoneLength)]
    public string Phone { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Null while the branch is active.</summary>
    public BranchInactiveReason? InactiveReason { get; set; }

    public bool IsPublished { get; set; }

    /// <summary>A branch is placed in an active unit of markaz level or lower.</summary>
    public static bool CanBeIn(GeoUnit geoUnit)
    {
        return geoUnit.IsActive && geoUnit.Level >= GeoLevel.Markaz;
    }
}

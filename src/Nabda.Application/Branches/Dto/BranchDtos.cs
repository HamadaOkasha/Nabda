using Abp.Application.Services.Dto;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Branches.Dto;

public class BranchDto : EntityDto
{
    public string Name { get; set; }

    public string Address { get; set; }

    public int GeoUnitId { get; set; }

    public decimal? Latitude { get; set; }

    public decimal? Longitude { get; set; }

    public string Phone { get; set; }

    public bool IsActive { get; set; }

    public BranchInactiveReason? InactiveReason { get; set; }

    public bool IsPublished { get; set; }
}

public class CreateBranchDto
{
    [Required]
    [StringLength(Branch.MaxNameLength)]
    public string Name { get; set; }

    [Required]
    [StringLength(Branch.MaxAddressLength)]
    public string Address { get; set; }

    public int GeoUnitId { get; set; }

    [Range(-90d, 90d)]
    public decimal? Latitude { get; set; }

    [Range(-180d, 180d)]
    public decimal? Longitude { get; set; }

    /// <summary>A mobile number, or a landline with its area code.</summary>
    [StringLength(Branch.MaxPhoneLength)]
    public string Phone { get; set; }
}

public class UpdateBranchDto : CreateBranchDto, IEntityDto
{
    public int Id { get; set; }
}

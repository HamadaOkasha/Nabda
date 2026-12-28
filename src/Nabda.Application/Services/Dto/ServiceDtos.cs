using Abp.Application.Services.Dto;
using Nabda.Dto;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Services.Dto;

public class ServiceDto : EntityDto
{
    public string NameAr { get; set; }

    public string NameEn { get; set; }

    public string Description { get; set; }

    public ServiceType Type { get; set; }

    public decimal Price { get; set; }

    public int DurationMinutes { get; set; }

    public int BufferMinutes { get; set; }

    public PaymentPolicy PaymentPolicy { get; set; }

    public decimal? DepositAmount { get; set; }

    public bool NeedsApproval { get; set; }

    public bool BookingEnabled { get; set; }

    public bool IsActive { get; set; }

    /// <summary>Null for a service that asks nothing of the patient.</summary>
    public ProcedureRequirementDto Requirements { get; set; }

    public List<int> BranchIds { get; set; }
}

public abstract class ServiceInputDto
{
    [Required]
    [StringLength(Service.MaxNameLength)]
    public string NameAr { get; set; }

    [StringLength(Service.MaxNameLength)]
    public string NameEn { get; set; }

    [StringLength(Service.MaxDescriptionLength)]
    public string Description { get; set; }

    [EnumDataType(typeof(ServiceType))]
    public ServiceType Type { get; set; }

    /// <summary>Egyptian pounds.</summary>
    public decimal Price { get; set; }

    public int DurationMinutes { get; set; }

    public int BufferMinutes { get; set; }

    [EnumDataType(typeof(PaymentPolicy))]
    public PaymentPolicy PaymentPolicy { get; set; }

    public decimal? DepositAmount { get; set; }

    public bool NeedsApproval { get; set; }

    /// <summary>For a procedure only: leaving it out means that it asks nothing.</summary>
    public ProcedureRequirementDto Requirements { get; set; }
}

public class CreateServiceDto : ServiceInputDto
{
    public bool BookingEnabled { get; set; } = true;
}

public class UpdateServiceDto : ServiceInputDto, IEntityDto
{
    public int Id { get; set; }

    /// <summary>Must be given: leaving it out would otherwise turn booking on or off.</summary>
    [Required]
    public bool? BookingEnabled { get; set; }
}

/// <summary>All the branches that offer the service from now on.</summary>
public class SetServiceBranchesDto : ConfirmChangeDto
{
    [Required]
    public List<int> BranchIds { get; set; }
}

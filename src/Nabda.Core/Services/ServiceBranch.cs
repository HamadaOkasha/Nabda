using Abp.Domain.Entities.Auditing;
using Nabda.Data;

namespace Nabda.Services;

/// <summary>A service offered at a branch.</summary>
public class ServiceBranch : FullAuditedEntity, IHasOwnerDoctor
{
    public int? TenantId { get; set; }

    public int OwnerDoctorId { get; set; }

    public int ServiceId { get; set; }

    public int BranchId { get; set; }
}

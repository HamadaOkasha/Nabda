using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using Nabda.Doctors;
using System.ComponentModel.DataAnnotations;

namespace Nabda.PublicPages;

/// <summary>
/// Every page link a doctor has ever had, with the current one (<see cref="Doctor.Slug"/>). An old link leads to the
/// current page, and is never given to another doctor. Platform data: no tenant filter.
/// </summary>
[PlatformData]
public class DoctorSlug : CreationAuditedEntity, IAppendOnly
{
    public int DoctorId { get; set; }

    [Required]
    [StringLength(Doctor.MaxSlugLength)]
    public string Slug { get; set; }
}

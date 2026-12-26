using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Doctors;

/// <summary>
/// One status change of an application: who (CreatorUserId), when (CreationTime) and why. Never edited.
/// Platform data: no tenant filter.
/// </summary>
[PlatformData]
public class DoctorApplicationStatusHistory : CreationAuditedEntity<long>
{
    public int ApplicationId { get; set; }

    public ApplicationStatus FromStatus { get; set; }

    public ApplicationStatus ToStatus { get; set; }

    [StringLength(Doctor.MaxReasonLength)]
    public string Reason { get; set; }
}

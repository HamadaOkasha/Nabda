using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.PublicPages;

public enum PageReportReason : byte
{
    WrongDetails = 1,

    /// <summary>The visitor doubts the doctor, the licence or the title.</summary>
    NotTheDoctor = 2,

    Offensive = 3,

    Other = 4
}

/// <summary>What a visitor has said about a doctor's page. Who they are is not recorded. Platform data: no tenant.</summary>
[PlatformData]
public class PageReport : CreationAuditedEntity<long>
{
    public const int MaxDetailsLength = 500;

    public int DoctorId { get; set; }

    public PageReportReason Reason { get; set; }

    [StringLength(MaxDetailsLength)]
    public string Details { get; set; }

    /// <summary>Null until an employee has dealt with it.</summary>
    public DateTime? ClosedAt { get; set; }

    public long? ClosedByUserId { get; set; }
}

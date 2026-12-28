using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Medical;

/// <summary>
/// What the doctor wrote about one appointment, whose day, branch and service it shares. The text is in the versions,
/// which are only added. Change it through <see cref="MedicalVisitManager"/> only.
/// </summary>
public class MedicalVisit : AuditedEntity<long>, IClinicData
{
    public int TenantId { get; set; }

    public long AppointmentId { get; set; }

    /// <summary>Of the appointment.</summary>
    public long TenantPatientId { get; set; }

    /// <summary>Of the version that counts.</summary>
    public int VersionNumber { get; set; }

    /// <summary>A copy from the last version.</summary>
    public DateOnly? RecommendedFollowUpDate { get; set; }

    /// <summary>Written by mistake. It stays readable, and writing it again brings it back.</summary>
    public bool IsVoided { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; }
}

public class MedicalVisitVersion : CreationAuditedEntity<long>, IClinicData, IAppendOnly
{
    public const int MaxTextLength = 4000;
    public const int MaxComplaintLength = 1000;
    public const int MaxVoidReasonLength = 500;
    public const int MaxMedicines = 30;

    public int TenantId { get; set; }

    public long MedicalVisitId { get; set; }

    public int VersionNumber { get; set; }

    [StringLength(MaxComplaintLength)]
    public string Complaint { get; set; }

    [StringLength(MaxTextLength)]
    public string Diagnosis { get; set; }

    [StringLength(MaxTextLength)]
    public string Notes { get; set; }

    [StringLength(MaxTextLength)]
    public string Treatment { get; set; }

    /// <summary>A list of <see cref="Medicine"/> as JSON, or null.</summary>
    public string MedicinesJson { get; set; }

    [StringLength(MaxTextLength)]
    public string Recommendations { get; set; }

    public DateOnly? RecommendedFollowUpDate { get; set; }

    public bool IsVoided { get; set; }

    [StringLength(MaxVoidReasonLength)]
    public string VoidReason { get; set; }
}

/// <param name="Instructions">How much, how often and for how long.</param>
public record Medicine(string Name, string Instructions)
{
    public const int MaxNameLength = 200;
    public const int MaxInstructionsLength = 500;
}

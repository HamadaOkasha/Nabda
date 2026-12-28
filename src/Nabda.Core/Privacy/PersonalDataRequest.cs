using Abp.Domain.Entities;
using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using Nabda.Patients;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Privacy;

public enum PersonalDataRequestKind : byte
{
    /// <summary>A copy of what Nabda knows about them.</summary>
    Copy = 1,

    Correct = 2,

    Delete = 3,

    WithdrawConsent = 4
}

/// <summary>
/// What a person asks about their own data. The law gives <see cref="WorkingDaysToAnswer"/> working days. Platform data:
/// it names no clinic, as the platform must not tell which doctor a patient sees.
/// </summary>
[PlatformData]
public class PersonalDataRequest : Entity<long>, IHasCreationTime
{
    public const int WorkingDaysToAnswer = 6;
    public const int MaxDetailsLength = 500;
    public const int MaxAnswerLength = 1000;

    public DateTime CreationTime { get; set; }

    /// <summary>The patient account that asked. Null if an employee wrote it down.</summary>
    public long? UserId { get; set; }

    [Required]
    [StringLength(Patient.MaxNameLength)]
    public string FullName { get; set; }

    [Required]
    [StringLength(Patient.MaxPhoneLength)]
    public string Phone { get; set; }

    public PersonalDataRequestKind Kind { get; set; }

    [StringLength(MaxDetailsLength)]
    public string Details { get; set; }

    /// <summary>In Egypt.</summary>
    public DateOnly DueOn { get; set; }

    public DateTime? ClosedAt { get; set; }

    public long? ClosedByUserId { get; set; }

    /// <summary>What was done, for the record.</summary>
    [StringLength(MaxAnswerLength)]
    public string Answer { get; set; }
}

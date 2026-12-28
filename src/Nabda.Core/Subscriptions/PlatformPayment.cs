using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Subscriptions;

public enum PlatformPaymentMethod : byte
{
    Cash = 1,
    BankTransfer = 2,
    Wallet = 3,
    InstaPay = 4,

    /// <summary>Time that Nabda gives, such as a trial.</summary>
    Free = 5
}

/// <summary>
/// What a doctor paid to Nabda, as recorded by the staff member in CreatorUserId. What doctors
/// send themselves is a <see cref="PaymentRequest"/> first. Platform data, append only.
/// </summary>
[PlatformData]
public class PlatformPayment : CreationAuditedEntity<long>, IAppendOnly
{
    public const int MaxReferenceNumberLength = 64;
    public const int MaxNoteLength = 500;
    public const int MaxMonths = 12;

    public int DoctorId { get; set; }

    public int PlanId { get; set; }

    public int Months { get; set; }

    public PlatformPaymentMethod Method { get; set; }

    /// <summary>Of the transfer. Null for cash and free time.</summary>
    [StringLength(MaxReferenceNumberLength)]
    public string ReferenceNumber { get; set; }

    public decimal Amount { get; set; }

    /// <summary>The price of the plan on that day, for all the months.</summary>
    public decimal ExpectedAmount { get; set; }

    /// <summary>In Egypt.</summary>
    public DateOnly PaidOn { get; set; }

    /// <summary>Why less than the price was accepted.</summary>
    [StringLength(MaxNoteLength)]
    public string Note { get; set; }
}

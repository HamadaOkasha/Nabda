using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using Nabda.Doctors;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Subscriptions;

public enum PaymentRequestStatus : byte
{
    Pending = 1,
    Confirmed = 2,
    Rejected = 3
}

/// <summary>
/// A transfer that a doctor says they made, with its receipt. It proves nothing: only an employee who has seen the money
/// makes it a <see cref="PlatformPayment"/>. Platform data: no tenant filter.
/// </summary>
[PlatformData]
public class PaymentRequest : CreationAuditedEntity<long>
{
    public int DoctorId { get; set; }

    public int PlanId { get; set; }

    public int Months { get; set; }

    public PlatformPaymentMethod Method { get; set; }

    [Required]
    [StringLength(PlatformPayment.MaxReferenceNumberLength)]
    public string ReferenceNumber { get; set; }

    public decimal Amount { get; set; }

    /// <summary>In Egypt.</summary>
    public DateOnly PaidOn { get; set; }

    public Guid ReceiptFileId { get; set; }

    public PaymentRequestStatus Status { get; set; } = PaymentRequestStatus.Pending;

    public DateTime? ReviewedAt { get; set; }

    public long? ReviewedByUserId { get; set; }

    [StringLength(Doctor.MaxReasonLength)]
    public string RejectReason { get; set; }

    /// <summary>What the employee recorded, which can differ from what is here.</summary>
    public long? PaymentId { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; }
}

using Abp.Domain.Entities.Auditing;
using Nabda.Bookings;
using Nabda.Data;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Payments;

public enum AppointmentPaymentReview : byte
{
    /// <summary>The patient says they paid. It counts for nothing until someone at the clinic has seen the money.</summary>
    Waiting = 1,
    Accepted = 2,
    Rejected = 3
}

/// <summary>Money for an appointment. Change it through <see cref="AppointmentPaymentManager"/> only, which keeps the log.</summary>
public class AppointmentPayment : CreationAuditedEntity<long>, IClinicData
{
    public const int MaxReferenceNumberLength = 64;

    public int TenantId { get; set; }

    public long AppointmentId { get; set; }

    public ClinicPaymentMethod Method { get; set; }

    /// <summary>Where the money went. Null for cash, and if it is not known.</summary>
    public int? PaymentAccountId { get; set; }

    /// <summary>Egyptian pounds. What the patient wrote, until the clinic accepts what it received.</summary>
    public decimal Amount { get; set; }

    public AppointmentPaymentReview Status { get; set; }

    /// <summary>Of the transfer, in capitals. Accepted once for each clinic and method. Null for cash.</summary>
    [StringLength(MaxReferenceNumberLength)]
    public string ReferenceNumber { get; set; }

    /// <summary>Null for what the clinic recorded itself.</summary>
    public Guid? ReceiptFileId { get; set; }

    public AppointmentActor SentBy { get; set; }

    /// <summary>For the patient.</summary>
    [StringLength(PaymentVerificationLog.MaxReasonLength)]
    public string RejectReason { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; }
}

/// <summary>One step of a payment, never edited. Who is <c>CreatorUserId</c>, or the patient if it is null.</summary>
public class PaymentVerificationLog : CreationAuditedEntity<long>, IClinicData, IAppendOnly
{
    public const int MaxReasonLength = 500;

    public int TenantId { get; set; }

    public long AppointmentPaymentId { get; set; }

    public AppointmentPaymentReview? FromStatus { get; set; }

    public AppointmentPaymentReview ToStatus { get; set; }

    [StringLength(MaxReasonLength)]
    public string Reason { get; set; }
}

/// <summary>Money given back, never edited. All refunds of a payment together are at most its amount.</summary>
public class PaymentRefund : CreationAuditedEntity<long>, IClinicData, IAppendOnly
{
    public int TenantId { get; set; }

    public long AppointmentPaymentId { get; set; }

    public decimal Amount { get; set; }

    public ClinicPaymentMethod Method { get; set; }

    /// <summary>Null for cash.</summary>
    [StringLength(AppointmentPayment.MaxReferenceNumberLength)]
    public string ReferenceNumber { get; set; }

    [Required]
    [StringLength(PaymentVerificationLog.MaxReasonLength)]
    public string Reason { get; set; }
}

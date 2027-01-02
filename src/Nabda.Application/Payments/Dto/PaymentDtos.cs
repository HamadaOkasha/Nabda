using Abp.Application.Services.Dto;
using Nabda.Bookings;
using Nabda.Dto;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Payments.Dto;

public class PaymentAccountInputDto
{
    /// <summary>A wallet or InstaPay.</summary>
    [EnumDataType(typeof(ClinicPaymentMethod))]
    public ClinicPaymentMethod Method { get; set; }

    [Required]
    [StringLength(ClinicPaymentAccount.MaxAccountNumberLength)]
    public string AccountNumber { get; set; }

    [Required]
    [StringLength(ClinicPaymentAccount.MaxAccountNameLength)]
    public string AccountName { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Egyptian pounds. Null for no limit.</summary>
    [Range(1, ClinicPaymentAccount.MaxMonthlyLimit)]
    public decimal? MonthlyLimit { get; set; }
}

public class PaymentAccountDto : PaymentAccountInputDto, IEntityDto
{
    public int Id { get; set; }
}

public class PaymentAccountUsageDto : PaymentAccountDto
{
    /// <summary>What the clinic accepted this month.</summary>
    public decimal UsedThisMonth { get; set; }

    public bool IsNearLimit { get; set; }

    /// <summary>Patients do not see it until the next month.</summary>
    public bool IsLimitReached { get; set; }
}

public class SetPaymentAccountActiveDto : EntityDto
{
    public bool IsActive { get; set; }
}

/// <summary>To choose where a transfer arrived.</summary>
public class PaymentAccountOptionDto : EntityDto
{
    public ClinicPaymentMethod Method { get; set; }

    public string AccountNumber { get; set; }

    public string AccountName { get; set; }
}

public enum PaymentListFilter : byte
{
    /// <summary>Receipts that nobody has checked, oldest first.</summary>
    Waiting = 1,

    /// <summary>What the clinic has to give back.</summary>
    RefundDue = 2,
    All = 3
}

public class GetPaymentsDto : PagedRequestDto
{
    [EnumDataType(typeof(PaymentListFilter))]
    public PaymentListFilter Filter { get; set; } = PaymentListFilter.Waiting;
}

public class PaymentDto : EntityDto<long>
{
    public long AppointmentId { get; set; }

    public string AppointmentNumber { get; set; }

    public AppointmentStatus AppointmentStatus { get; set; }

    public DateOnly AppointmentDate { get; set; }

    public string PatientName { get; set; }

    public string ServiceName { get; set; }

    /// <summary>Of the appointment, with what was added to it.</summary>
    public decimal TotalPrice { get; set; }

    public ClinicPaymentMethod Method { get; set; }

    public int? PaymentAccountId { get; set; }

    public decimal Amount { get; set; }

    public AppointmentPaymentReview Status { get; set; }

    public string ReferenceNumber { get; set; }

    public Guid? ReceiptFileId { get; set; }

    public string RejectReason { get; set; }

    public DateTime Time { get; set; }

    public decimal Refunded { get; set; }

    /// <summary>The appointment was cancelled or missed, and this money is not the clinic's to keep.</summary>
    public bool OwesRefund { get; set; }
}

public class RefundDto : EntityDto<long>
{
    public long PaymentId { get; set; }

    public decimal Amount { get; set; }

    public ClinicPaymentMethod Method { get; set; }

    public string ReferenceNumber { get; set; }

    public string Reason { get; set; }

    public DateTime Time { get; set; }
}

/// <summary>All the money of one appointment.</summary>
public class AppointmentMoneyDto
{
    /// <summary>When it was booked.</summary>
    public decimal Price { get; set; }

    /// <summary>What was added since, without what was voided.</summary>
    public decimal ExtraCharges { get; set; }

    /// <summary>Both together: what the patient pays in all.</summary>
    public decimal TotalPrice { get; set; }

    public List<ChargeDto> Charges { get; set; }

    /// <summary>Not before it is confirmed, and not after it was cancelled or missed.</summary>
    public bool CanAddCharge { get; set; }

    /// <summary>What the patient had to transfer when they booked.</summary>
    public decimal DepositDue { get; set; }

    /// <summary>Accepted, less what was given back.</summary>
    public decimal Held { get; set; }

    public List<PaymentDto> Payments { get; set; }

    public List<RefundDto> Refunds { get; set; }
}

public class ChargeDto : EntityDto<long>
{
    public string Description { get; set; }

    public decimal Amount { get; set; }

    public DateTime Time { get; set; }

    public string AddedBy { get; set; }

    public bool IsVoided { get; set; }

    public string VoidReason { get; set; }
}

public class AddChargeDto
{
    /// <summary>As in <see cref="RecordPaymentDto.Key"/>.</summary>
    [Required]
    public Guid? Key { get; set; }

    public long AppointmentId { get; set; }

    [Required]
    [StringLength(AppointmentCharge.MaxDescriptionLength)]
    public string Description { get; set; }

    public decimal Amount { get; set; }
}

public class VoidChargeDto : EntityDto<long>
{
    [Required]
    [StringLength(PaymentVerificationLog.MaxReasonLength)]
    public string Reason { get; set; }
}

public class AcceptPaymentDto : EntityDto<long>
{
    /// <summary>What was received.</summary>
    public decimal Amount { get; set; }

    [Required]
    [StringLength(AppointmentPayment.MaxReferenceNumberLength)]
    public string ReferenceNumber { get; set; }

    /// <summary>Where it arrived. Null to keep what the patient said.</summary>
    public int? PaymentAccountId { get; set; }
}

public class RejectPaymentDto : EntityDto<long>
{
    /// <summary>The patient reads it.</summary>
    [Required]
    [StringLength(PaymentVerificationLog.MaxReasonLength)]
    public string Reason { get; set; }
}

public class RecordPaymentDto
{
    /// <summary>A new one for each payment. A request that is sent again with its key is recorded once.</summary>
    [Required]
    public Guid? Key { get; set; }

    public long AppointmentId { get; set; }

    [EnumDataType(typeof(ClinicPaymentMethod))]
    public ClinicPaymentMethod Method { get; set; }

    public decimal Amount { get; set; }

    /// <summary>Of a transfer.</summary>
    [StringLength(AppointmentPayment.MaxReferenceNumberLength)]
    public string ReferenceNumber { get; set; }

    /// <summary>Of a transfer, if it is known.</summary>
    public int? PaymentAccountId { get; set; }
}

public class RefundPaymentDto : EntityDto<long>
{
    /// <summary>As in <see cref="RecordPaymentDto.Key"/>.</summary>
    [Required]
    public Guid? Key { get; set; }

    [EnumDataType(typeof(ClinicPaymentMethod))]
    public ClinicPaymentMethod Method { get; set; }

    public decimal Amount { get; set; }

    /// <summary>Of a transfer.</summary>
    [StringLength(AppointmentPayment.MaxReferenceNumberLength)]
    public string ReferenceNumber { get; set; }

    [Required]
    [StringLength(PaymentVerificationLog.MaxReasonLength)]
    public string Reason { get; set; }
}

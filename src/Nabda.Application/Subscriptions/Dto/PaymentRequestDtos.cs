using Abp.Application.Services.Dto;
using Abp.Auditing;
using Nabda.Doctors;
using Nabda.Dto;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Subscriptions.Dto;

public class PaymentInstructionsDto
{
    public const int MaxLength = 1000;

    /// <summary>Where to transfer the money to. Shown to doctors as it is written.</summary>
    [Required]
    [StringLength(MaxLength)]
    public string TextAr { get; set; }

    [Required]
    [StringLength(MaxLength)]
    public string TextEn { get; set; }
}

/// <summary>What the signed-in doctor needs to pay for a plan.</summary>
public class PaymentOptionsDto
{
    /// <summary>Those on sale, and the clinic's own.</summary>
    public List<PlanDto> Plans { get; set; }

    /// <summary>Null before the first payment.</summary>
    public int? CurrentPlanId { get; set; }

    /// <summary>Before this day only the same or a higher plan can be paid for. Null if every plan can.</summary>
    public DateOnly? LowerPlansFrom { get; set; }

    /// <summary>How many times a more expensive plan costs the difference of the prices, besides its own months.</summary>
    public int MonthsToTopUp { get; set; }

    public PaymentInstructionsDto Instructions { get; set; }

    /// <summary>A suspended doctor contacts Nabda instead of paying.</summary>
    public bool IsAccountActive { get; set; }

    /// <summary>False while a receipt waits, before the page is published, and before the final approval.</summary>
    public bool CanSend { get; set; }

    /// <summary>Null if none was sent, or if a payment was recorded after it was rejected.</summary>
    public SentPaymentDto LastRequest { get; set; }
}

public class SentPaymentDto
{
    public PaymentRequestStatus Status { get; set; }

    public string PlanNameAr { get; set; }

    public string PlanNameEn { get; set; }

    public int Months { get; set; }

    public PlatformPaymentMethod Method { get; set; }

    public string ReferenceNumber { get; set; }

    public decimal Amount { get; set; }

    public DateOnly PaidOn { get; set; }

    public Guid ReceiptFileId { get; set; }

    public DateTime SentAt { get; set; }

    public string RejectReason { get; set; }
}

public class PaymentRequestDto : SentPaymentDto
{
    public long Id { get; set; }

    /// <summary>Send it back to confirm or reject.</summary>
    public byte[] RowVersion { get; set; }

    public string DoctorName { get; set; }

    /// <summary>The doctor has no clinic yet: confirming creates it.</summary>
    public bool IsFirst { get; set; }

    public int PlanId { get; set; }

    /// <summary>The plan of the clinic now. Null for a first payment.</summary>
    public int? CurrentPlanId { get; set; }

    public string CurrentPlanNameAr { get; set; }

    public string CurrentPlanNameEn { get; set; }

    /// <summary>See <see cref="PaymentOptionsDto.MonthsToTopUp"/>.</summary>
    public int MonthsToTopUp { get; set; }

    /// <summary>What these months of the plan cost today, with the top-up.</summary>
    public decimal ExpectedAmount { get; set; }
}

public class GetPaymentRequestsInput : PagedRequestDto
{
    [EnumDataType(typeof(PaymentRequestStatus))]
    public PaymentRequestStatus Status { get; set; } = PaymentRequestStatus.Pending;
}

public class ConfirmPaymentRequestInput : EntityDto<long>
{
    [Required]
    public byte[] RowVersion { get; set; }

    /// <summary>What was received, which can differ from what the doctor wrote.</summary>
    [Required]
    public PaymentInput Payment { get; set; }
}

public class RejectPaymentRequestInput : EntityDto<long>
{
    [Required]
    public byte[] RowVersion { get; set; }

    /// <summary>The doctor reads it.</summary>
    [Required]
    [StringLength(Doctor.MaxReasonLength)]
    [DisableAuditing] // It is on the request
    public string Reason { get; set; }
}

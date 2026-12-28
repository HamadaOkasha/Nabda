using Abp.Application.Services.Dto;
using Abp.Auditing;
using Nabda.Doctors;
using Nabda.Dto;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Subscriptions.Dto;

public enum ClinicStage : byte
{
    /// <summary>The licence was accepted, and the doctor has not paid yet.</summary>
    WaitingForPayment = 1,

    /// <summary>Paid. The time starts with the final approval.</summary>
    WaitingForApproval = 2,

    Active = 3,

    /// <summary>The paid time is over.</summary>
    Expired = 4,

    /// <summary>The final review said no, after the payment. For good.</summary>
    Rejected = 5
}

public class GetClinicsInput : PagedRequestDto
{
    /// <summary>Null for all.</summary>
    [EnumDataType(typeof(ClinicStage))]
    public ClinicStage? Stage { get; set; }

    [StringLength(Doctor.MaxNameLength)]
    [DisableAuditing]
    public string Keyword { get; set; }
}

public class ClinicDto
{
    public int DoctorId { get; set; }

    public string DoctorName { get; set; }

    public ClinicStage Stage { get; set; }

    public AccountStatus AccountStatus { get; set; }

    /// <summary>Why the account was suspended.</summary>
    public string AccountStatusReason { get; set; }

    /// <summary>Visitors do not see the page.</summary>
    public bool IsHidden { get; set; }

    public string HiddenReason { get; set; }

    public VerificationStatus VerificationStatus { get; set; }

    public DoctorTitle? RequestedTitle { get; set; }

    public int ApplicationId { get; set; }

    /// <summary>Send it back to activate or approve.</summary>
    public byte[] ApplicationRowVersion { get; set; }

    /// <summary>Null before payment, as is everything below.</summary>
    public int? SubscriptionId { get; set; }

    /// <summary>Send it back to renew.</summary>
    public byte[] SubscriptionRowVersion { get; set; }

    public int? PlanId { get; set; }

    public string PlanNameAr { get; set; }

    public string PlanNameEn { get; set; }

    public DateOnly? PeriodEnd { get; set; }

    /// <summary>What Nabda has to give back to a rejected doctor. Null if nothing.</summary>
    public decimal? RefundDue { get; set; }

    /// <summary>How many times a more expensive plan costs the difference of the prices, besides its own months.</summary>
    public int MonthsToTopUp { get; set; }

    /// <summary>The doctor sent a receipt. It is reviewed first: no payment can be recorded by hand meanwhile.</summary>
    public bool HasPaymentRequest { get; set; }
}

public class PaymentInput
{
    [Range(1, PlatformPayment.MaxMonths)]
    public int Months { get; set; } = 1;

    [EnumDataType(typeof(PlatformPaymentMethod))]
    public PlatformPaymentMethod Method { get; set; }

    /// <summary>Of the transfer. Not needed for cash and free time.</summary>
    [StringLength(PlatformPayment.MaxReferenceNumberLength)]
    [DisableAuditing] // It is on the payment
    public string ReferenceNumber { get; set; }

    [Range(0, (double)SubscriptionPlan.MaxPrice * PlatformPayment.MaxMonths)]
    public decimal Amount { get; set; }

    /// <summary>The day in Egypt.</summary>
    [Required]
    public DateOnly? PaidOn { get; set; }

    /// <summary>Needed when less than the price was paid.</summary>
    [StringLength(PlatformPayment.MaxNoteLength)]
    [DisableAuditing] // It is on the payment
    public string Note { get; set; }

    public PaymentDetails ToDetails() => new(Months, Method, ReferenceNumber, Amount, PaidOn.Value, Note);
}

public class ActivateClinicInput
{
    public int ApplicationId { get; set; }

    [Required]
    public byte[] RowVersion { get; set; }

    public int PlanId { get; set; }

    [Required]
    public PaymentInput Payment { get; set; }
}

public class RejectDoctorInput
{
    public int ApplicationId { get; set; }

    [Required]
    public byte[] RowVersion { get; set; }

    /// <summary>The doctor reads it.</summary>
    [Required]
    [StringLength(Doctor.MaxReasonLength)]
    [DisableAuditing] // It is on the doctor
    public string Reason { get; set; }
}

public class RefundDoctorInput
{
    public int DoctorId { get; set; }

    [EnumDataType(typeof(PlatformPaymentMethod))]
    public PlatformPaymentMethod Method { get; set; }

    /// <summary>Of the transfer. Not needed for cash.</summary>
    [StringLength(PlatformPayment.MaxReferenceNumberLength)]
    [DisableAuditing] // It is on the refund
    public string ReferenceNumber { get; set; }

    /// <summary>The day in Egypt.</summary>
    [Required]
    public DateOnly? RefundedOn { get; set; }

    [StringLength(PlatformPayment.MaxNoteLength)]
    [DisableAuditing] // It is on the refund
    public string Note { get; set; }
}

public class ApproveDoctorInput
{
    public int ApplicationId { get; set; }

    [Required]
    public byte[] RowVersion { get; set; }

    /// <summary>What the documents prove. Null for none.</summary>
    [EnumDataType(typeof(DoctorTitle))]
    public DoctorTitle? Title { get; set; }
}

public class RenewSubscriptionInput
{
    public int SubscriptionId { get; set; }

    [Required]
    public byte[] RowVersion { get; set; }

    /// <summary>Null to keep the plan.</summary>
    public int? PlanId { get; set; }

    [Required]
    public PaymentInput Payment { get; set; }
}

public class SuspendDoctorInput
{
    public int DoctorId { get; set; }

    [Required]
    [StringLength(Doctor.MaxReasonLength)]
    [DisableAuditing] // It is on the doctor
    public string Reason { get; set; }
}

public class ReactivateDoctorInput
{
    public int DoctorId { get; set; }
}

public class SubscriptionDto
{
    /// <summary>Why the final review rejected the doctor. Null for others.</summary>
    public string RejectReason { get; set; }

    public string PlanNameAr { get; set; }

    public string PlanNameEn { get; set; }

    public decimal MonthlyPrice { get; set; }

    public ClinicStage Stage { get; set; }

    /// <summary>The last day with new bookings, in Egypt. Null until the final approval.</summary>
    public DateOnly? PeriodEnd { get; set; }

    public int MaxBranches { get; set; }

    public int MaxReceptionists { get; set; }

    public int MaxMonthlyMessages { get; set; }

    public bool MedicalRecords { get; set; }

    public bool MedicalAttachments { get; set; }

    public bool FollowUps { get; set; }
}

using Nabda.Bookings;
using Nabda.Payments;
using Nabda.Services;
using Nabda.Services.Dto;
using System;
using System.Collections.Generic;
using System.IO;

namespace Nabda.PublicPages.Dto;

/// <summary>A free time. Why another is not free is the clinic's business.</summary>
public class PublicSlotDto
{
    /// <summary>What to send back to choose it, see <see cref="Guests.SlotCode"/>.</summary>
    public string Code { get; set; }

    public DateOnly Date { get; set; }

    /// <summary>Null for a session that is booked without times.</summary>
    public TimeOnly? Time { get; set; }

    /// <summary>When the session starts.</summary>
    public TimeOnly SessionStart { get; set; }
}

public class PublicTimesDto
{
    /// <summary>In order, of the first few days that have any.</summary>
    public List<PublicSlotDto> Slots { get; set; }

    /// <summary>Where to go on. Null if there are no more.</summary>
    public DateOnly? NextFrom { get; set; }
}

/// <summary>What the patient is shown before they book.</summary>
public class PublicOfferDto
{
    public PublicSlotDto Slot { get; set; }

    public decimal Price { get; set; }

    /// <summary>What the patient has to transfer now. Zero if they pay at the clinic.</summary>
    public decimal DepositDue { get; set; }

    public bool KeepDeposit { get; set; }

    public int CancellationDeadlineHours { get; set; }
}

public class HoldTimeDto
{
    public string Slug { get; set; }

    public int BranchId { get; set; }

    public int ServiceId { get; set; }

    public string Slot { get; set; }

    /// <summary>Made with the form: the same form sent twice keeps one time.</summary>
    public Guid Key { get; set; }

    public string FullName { get; set; }

    public string Phone { get; set; }

    /// <summary>Asked for a procedure that is not for every age.</summary>
    public int? Age { get; set; }

    public Gender? Gender { get; set; }

    public bool HasReferral { get; set; }

    /// <summary>Null if the patient did not agree.</summary>
    public string ConsentVersion { get; set; }
}

public class HeldTimeDto
{
    public Guid PublicId { get; set; }

    public string Token { get; set; }

    public string Phone { get; set; }

    public string FullName { get; set; }

    public DateOnly Date { get; set; }

    public TimeOnly? Time { get; set; }

    /// <summary>Earlier than usual if the same form was sent again.</summary>
    public DateTime ExpiresAt { get; set; }

    /// <summary>As in <see cref="PublicOfferDto"/>. Then the code leads to the payment, and not yet to an appointment.</summary>
    public decimal DepositDue { get; set; }

    public GuestCodeDto Code { get; set; }
}

public class ConfirmTimeDto
{
    public string Slug { get; set; }

    public Guid PublicId { get; set; }

    public string Token { get; set; }

    public Guid Key { get; set; }

    /// <summary>From entering the code.</summary>
    public string Proof { get; set; }

    public string FullName { get; set; }

    public string ConsentVersion { get; set; }
}

/// <summary>A transfer that the patient has made, with its receipt.</summary>
public class GuestReceiptDto
{
    public ClinicPaymentMethod Method { get; set; }

    /// <summary>Null if the patient did not choose one that the page showed.</summary>
    public int? PaymentAccountId { get; set; }

    public decimal Amount { get; set; }

    public string ReferenceNumber { get; set; }

    /// <summary>Can be read again from its start.</summary>
    public Stream File { get; set; }
}

/// <summary>Where to send the money.</summary>
public class GuestPaymentAccountDto
{
    public int Id { get; set; }

    public ClinicPaymentMethod Method { get; set; }

    public string AccountNumber { get; set; }

    public string AccountName { get; set; }
}

public class GuestPaymentDto
{
    public AppointmentPaymentReview Status { get; set; }

    public decimal Amount { get; set; }

    public string RejectReason { get; set; }
}

/// <summary>A code that is on its way.</summary>
public class GuestCodeDto
{
    public Guid Reference { get; set; }

    public bool CanSendBySms { get; set; }
}

/// <summary>For the patient, after they have proven their phone.</summary>
public class GuestAppointmentDto
{
    public string Number { get; set; }

    public AppointmentStatus Status { get; set; }

    public string PatientName { get; set; }

    public string DoctorName { get; set; }

    /// <summary>Null if the doctor has no public page now.</summary>
    public string DoctorSlug { get; set; }

    public string BranchName { get; set; }

    public string Address { get; set; }

    public string BranchPhone { get; set; }

    public string ServiceName { get; set; }

    /// <summary>As they were when it was booked. Null for none.</summary>
    public ProcedureRequirementDto Requirements { get; set; }

    public decimal Price { get; set; }

    /// <summary>What the clinic added to the price, in one sum.</summary>
    public decimal ExtraCharges { get; set; }

    public decimal DepositDue { get; set; }

    /// <summary>Oldest first.</summary>
    public List<GuestPaymentDto> Payments { get; set; }

    /// <summary>What the clinic gave back so far.</summary>
    public decimal Refunded { get; set; }

    /// <summary>Whether the clinic still has to give money back.</summary>
    public bool OwesRefund { get; set; }

    /// <summary>Where to send the money. Null if no receipt is awaited.</summary>
    public List<GuestPaymentAccountDto> PaymentAccounts { get; set; }

    public bool KeepDeposit { get; set; }

    public DateOnly Date { get; set; }

    public TimeOnly? Time { get; set; }

    public TimeOnly SessionStart { get; set; }

    public int CancellationDeadlineHours { get; set; }

    public bool CanCancel { get; set; }

    public bool CanMove { get; set; }

    /// <summary>The doctor will not be there, and the patient has to choose another time or to cancel.</summary>
    public bool IsDoctorAway { get; set; }

    /// <summary>Until when they can book a follow-up of this visit here. Null if they cannot.</summary>
    public DateOnly? FollowUpUntil { get; set; }
}

/// <summary>A follow-up that the patient can book, and its times in one branch.</summary>
public class GuestFollowUpDto
{
    public decimal Price { get; set; }

    public decimal DepositDue { get; set; }

    public bool KeepDeposit { get; set; }

    public int CancellationDeadlineHours { get; set; }

    public DateOnly ValidUntil { get; set; }

    public List<GuestBranchDto> Branches { get; set; }

    /// <summary>The one of <see cref="Times"/>.</summary>
    public int BranchId { get; set; }

    public PublicTimesDto Times { get; set; }
}

/// <summary>What a patient can choose whose doctor will not be there.</summary>
public class GuestAwayDto
{
    /// <summary>The nearest times, in all branches.</summary>
    public List<GuestSuggestionDto> Suggestions { get; set; } = new();

    /// <summary>Empty if no time can be booked now. Then there is only the cancellation, or a call.</summary>
    public List<GuestBranchDto> Branches { get; set; } = new();

    /// <summary>The one of <see cref="Times"/>.</summary>
    public int BranchId { get; set; }

    public PublicTimesDto Times { get; set; }
}

public class GuestSuggestionDto
{
    public GuestBranchDto Branch { get; set; }

    public PublicSlotDto Slot { get; set; }
}

public class GuestBranchDto
{
    public int Id { get; set; }

    public string Name { get; set; }

    public string Address { get; set; }
}

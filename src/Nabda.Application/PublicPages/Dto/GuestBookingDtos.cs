using Nabda.Bookings;
using System;
using System.Collections.Generic;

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

    public decimal Price { get; set; }

    public DateOnly Date { get; set; }

    public TimeOnly? Time { get; set; }

    public TimeOnly SessionStart { get; set; }

    public int CancellationDeadlineHours { get; set; }

    public bool CanCancel { get; set; }

    public bool CanMove { get; set; }
}

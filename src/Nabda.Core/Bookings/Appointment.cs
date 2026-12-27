using System.ComponentModel.DataAnnotations;

namespace Nabda.Bookings;

public enum AppointmentStatus : byte
{
    Pending = 0,
    Confirmed = 1,
    ReschedulingPending = 2,
    Completed = 3,
    CancelledByDoctor = 4,
    CancelledByPatient = 5,
    NoShow = 6
}

public enum AppointmentPaymentStatus : byte
{
    Unpaid = 0,
    PendingVerification = 1,
    PartiallyPaid = 2,
    Paid = 3,
    PartiallyRefunded = 4,
    Refunded = 5
}

public enum AppointmentSource : byte
{
    Online = 1,
    Reception = 2,
    WalkIn = 3
}

public enum AppointmentType : byte
{
    Regular = 1,
    FollowUp = 2
}

/// <remarks>
/// The patient columns of the design (TenantPatientId, PatientId) and their indexes come with the patient tables.
/// The service's name, price, duration and policies are copies: later changes by the doctor do not affect them.
/// Change <see cref="Status"/> through <see cref="AppointmentManager"/> only, which keeps the history.
/// </remarks>
public class Appointment : BookedSlot
{
    public const int NumberLength = 8;
    public const int MaxRequirementsLength = 4000;

    /// <summary>Random, so that numbers cannot be guessed. Unique across the platform.</summary>
    [StringLength(NumberLength)]
    public string Number { get; set; }

    public AppointmentStatus Status { get; set; }

    public AppointmentPaymentStatus PaymentStatus { get; set; }

    public AppointmentSource Source { get; set; }

    public AppointmentType Type { get; set; } = AppointmentType.Regular;

    [Required]
    [StringLength(Services.Service.MaxNameLength)]
    public string ServiceName { get; set; }

    public int DurationMinutes { get; set; }

    public int BufferMinutes { get; set; }

    public int CancellationDeadlineHours { get; set; }

    public bool KeepDeposit { get; set; }

    [StringLength(MaxRequirementsLength)]
    public string Requirements { get; set; }

    public int RescheduleCount { get; set; }

    public long? OriginalAppointmentId { get; set; }
}

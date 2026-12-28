using Abp.UI;

namespace Nabda.Bookings;

public enum BookingRefusal
{
    SlotTaken,

    /// <summary>Too many requests for the same time. Nothing was saved.</summary>
    TryAgain,

    /// <summary>The idempotency key was already used for another request.</summary>
    KeyReused,

    /// <summary>Not offered, or not any more: the clinic's setup, the date or the doctor's page says no.</summary>
    NotAvailable,

    HoldExpired,

    /// <summary>The phone was not proven, or not in time.</summary>
    PhoneNotVerified,

    /// <summary>The phone keeps as many times as it may, for bookings that are not finished.</summary>
    TooManyHolds,

    /// <summary>The phone has as many bookings as it may, in all clinics or with this doctor on this day.</summary>
    TooManyBookings,

    /// <summary>Too late for the patient to change it, or already changed. They can call the clinic.</summary>
    ChangeNotAllowed
}

public class BookingRefusedException : UserFriendlyException
{
    public BookingRefusal Refusal { get; }

    public BookingRefusedException(BookingRefusal refusal, string message)
        : base(message)
    {
        Refusal = refusal;
    }
}

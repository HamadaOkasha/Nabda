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

    HoldExpired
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

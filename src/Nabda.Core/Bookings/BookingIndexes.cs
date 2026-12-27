namespace Nabda.Bookings;

/// <summary>Unique indexes whose refusal means something to the person booking.</summary>
public static class BookingIndexes
{
    public const string AppointmentSlot = "UX_Appointments_Slot";

    public const string IdempotencyKey = "UX_IdempotencyRecords_Key";
}

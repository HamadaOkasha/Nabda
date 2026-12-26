namespace Nabda.Locking;

public static class AppLockNames
{
    /// <summary>Shared for bookings, exclusive for changes of the doctor's setup.</summary>
    public static string Doctor(int doctorId) => $"Doctor:{doctorId}";
}

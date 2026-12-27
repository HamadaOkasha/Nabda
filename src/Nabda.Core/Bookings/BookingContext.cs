using System;
using System.Collections.Generic;
using System.Linq;

namespace Nabda.Bookings;

/// <summary>What the work of a booking transaction knows once it holds the locks.</summary>
public class BookingContext
{
    private readonly Func<BookingRefusal, BookingRefusedException> _refuse;

    public int TenantId { get; }

    public int DoctorId { get; }

    /// <summary>Read once, after the locks. Use it instead of the clock.</summary>
    public DateTime Now { get; }

    public IReadOnlyList<DateOnly> LockedDates { get; }

    public BookingContext(
        int tenantId,
        int doctorId,
        DateTime now,
        IReadOnlyList<DateOnly> lockedDates,
        Func<BookingRefusal, BookingRefusedException> refuse)
    {
        TenantId = tenantId;
        DoctorId = doctorId;
        Now = now;
        LockedDates = lockedDates;
        _refuse = refuse;
    }

    /// <summary>
    /// Call with the times computed from what was read inside the lock. The doctor's setup, such as a buffer, may have
    /// changed since the dates were chosen, and a date that is not locked is not protected.
    /// </summary>
    public void RequireLocked(DateOnly sessionDate, DateTime? startUtc, DateTime? blockedUntilUtc)
    {
        if (BookingDates.For(sessionDate, startUtc, blockedUntilUtc).Except(LockedDates).Any())
        {
            throw _refuse(BookingRefusal.TryAgain);
        }
    }

    public BookingRefusedException SlotTaken()
    {
        return _refuse(BookingRefusal.SlotTaken);
    }
}

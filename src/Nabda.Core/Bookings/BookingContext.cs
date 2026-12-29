using System;
using System.Collections.Generic;
using System.Linq;

namespace Nabda.Bookings;

/// <summary>
/// Proof that the booking locks are held, and what is known once they are. Only <see cref="BookingTransaction"/> makes
/// one, and it ends with the work, so that what needs a context cannot be done without the locks.
/// </summary>
public class BookingContext
{
    private readonly Func<BookingRefusal, BookingRefusedException> _refuse;
    private bool _isClosed;

    public int TenantId { get; }

    public int DoctorId { get; }

    /// <summary>Read once, after the locks. Use it instead of the clock.</summary>
    public DateTime Now { get; }

    /// <summary>
    /// When the work is done, or was, for a <see cref="Replay"/>. What the clinic did counts from this time; what others
    /// do meanwhile, such as holds, from <see cref="Now"/>.
    /// </summary>
    public DateTime At => Replay?.At ?? Now;

    /// <summary>Null for work of this moment.</summary>
    internal Replay Replay { get; }

    /// <summary>Null when every date is.</summary>
    public IReadOnlyList<DateOnly> LockedDates { get; }

    internal BookingContext(
        int tenantId,
        int doctorId,
        DateTime now,
        IReadOnlyList<DateOnly> lockedDates,
        Func<BookingRefusal, BookingRefusedException> refuse,
        Replay replay = null)
    {
        TenantId = tenantId;
        DoctorId = doctorId;
        Now = now;
        LockedDates = lockedDates;
        _refuse = refuse;
        Replay = replay;
    }

    /// <summary>
    /// Call with the times computed from what was read inside the lock. The doctor's setup, such as a buffer, may have
    /// changed since the dates were chosen, and a date that is not locked is not protected.
    /// </summary>
    public void RequireLocked(DateOnly sessionDate, DateTime? startUtc, DateTime? blockedUntilUtc)
    {
        if (_isClosed)
        {
            throw new InvalidOperationException("The booking transaction of this context has ended.");
        }

        if (LockedDates != null && BookingDates.For(sessionDate, startUtc, blockedUntilUtc).Except(LockedDates).Any())
        {
            throw _refuse(BookingRefusal.TryAgain);
        }
    }

    internal void Close()
    {
        _isClosed = true;
    }

    public BookingRefusedException SlotTaken()
    {
        return Refuse(BookingRefusal.SlotTaken);
    }

    /// <summary>To throw: a refusal rolls everything back, and is not remembered for the key of the request.</summary>
    public BookingRefusedException Refuse(BookingRefusal refusal)
    {
        return _refuse(refusal);
    }
}

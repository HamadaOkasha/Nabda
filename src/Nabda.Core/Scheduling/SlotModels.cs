using System;
using System.Collections.Generic;

namespace Nabda.Scheduling;

public enum SlotChannel
{
    Online,

    /// <summary>Clinic staff, and the doctor's preview.</summary>
    Clinic
}

/// <summary>Why a place cannot be booked. For staff only; do not show it to patients.</summary>
public enum SlotUnavailableReason
{
    Away,
    Past,
    TooSoon,
    BeyondHorizon,
    DoesNotFit,
    Break,
    Busy,
    Reserved,
    Full
}

public record SlotBranch(int Id, bool IsActive, bool IsPublished);

public record SlotService(
    int Id,
    int DurationMinutes,
    int BufferMinutes,
    bool IsActive,
    bool BookingEnabled,
    IReadOnlyCollection<int> BranchIds);

/// <summary>
/// An active appointment or a live hold. The times are null when it has no start time.
/// </summary>
public record SlotBooking(
    int ScheduleSessionId,
    DateOnly SessionDate,
    DateTime? StartUtc,
    DateTime? BlockedUntilUtc,
    bool UsesReservedSlot);

/// <summary>Everything the calculator needs to know. It reads nothing else.</summary>
public record SlotRequest
{
    public SlotBranch Branch { get; init; }

    public SlotService Service { get; init; }

    /// <summary>With their breaks and services.</summary>
    public IReadOnlyCollection<ScheduleSession> Sessions { get; init; } = [];

    public IReadOnlyCollection<ScheduleException> Exceptions { get; init; } = [];

    public IReadOnlyCollection<AbsencePeriod> Absences { get; init; } = [];

    /// <summary>
    /// Of this doctor in all branches: every row whose session date is in the asked range, starting a day
    /// early (walk-ins have no time, so only the date finds them), and every row whose UTC interval touches
    /// that range. Leave out the hold that is being confirmed.
    /// </summary>
    public IReadOnlyCollection<SlotBooking> Bookings { get; init; } = [];

    /// <summary>The initial values are used until the clinic has its own row.</summary>
    public DoctorSettings Settings { get; init; } = new();

    /// <summary>
    /// The device that may be booking the places of the clinic offline. Then the rest of the clinic leaves them free, like
    /// patients do.
    /// </summary>
    public string PlacesHeldBy { get; init; }

    public DateTime NowUtc { get; init; }

    public SlotChannel Channel { get; init; }

    /// <summary>Whether the places that are kept for the clinic are closed to who asks.</summary>
    internal SlotChannel PlacesFor => PlacesHeldBy == null ? Channel : SlotChannel.Online;
}

public record Slot
{
    /// <summary>The Egypt date of the start time, or the session date without one.</summary>
    public DateOnly Date { get; init; }

    public int ScheduleSessionId { get; init; }

    /// <summary>The day the session starts. After midnight it is the day before <see cref="Date"/>.</summary>
    public DateOnly SessionDate { get; init; }

    public TimeOnly? StartTime { get; init; }

    public DateTime? StartUtc { get; init; }

    public DateTime? EndUtc { get; init; }

    /// <summary>End plus the buffer of the service.</summary>
    public DateTime? BlockedUntilUtc { get; init; }

    /// <summary>What to store on a booking of this place.</summary>
    public bool UsesReservedSlot { get; init; }

    public SlotUnavailableReason? Reason { get; init; }

    public bool IsAvailable => Reason == null;
}

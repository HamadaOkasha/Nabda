using Nabda.Timing;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Nabda.Scheduling;

/// <summary>
/// The one implementation of what can be booked. Listing places and checking one place inside the booking
/// lock both use it. Whether the doctor can be booked at all is decided elsewhere.
/// </summary>
public static class SlotCalculator
{
    public static IReadOnlyList<Slot> GetSlots(SlotRequest request, DateOnly from, DateOnly to)
    {
        CheckUtc(request);
        var slots = new List<Slot>();

        // The day before, for sessions that run past midnight.
        for (var date = from.AddDays(-1); date <= to; date = date.AddDays(1))
        {
            foreach (var session in request.Sessions)
            {
                slots.AddRange(GetSessionSlots(request, session, date));
            }
        }

        return slots
            .Where(s => s.Date >= from && s.Date <= to)
            .OrderBy(s => s.Date)
            .ThenBy(s => s.StartUtc)
            .ThenBy(s => s.ScheduleSessionId)
            .ToList();
    }

    /// <summary>
    /// One place, identified by its start. A null start is a booking without a time: the only kind in
    /// <see cref="ScheduleMode.DailyCapacity"/>, and a walk-in of the clinic in the other modes.
    /// Returns null when the session does not offer such a place.
    /// </summary>
    public static Slot GetSlot(SlotRequest request, int scheduleSessionId, DateOnly sessionDate, DateTime? startUtc)
    {
        CheckUtc(request);

        var session = request.Sessions.FirstOrDefault(s => s.Id == scheduleSessionId);
        if (session == null)
        {
            return null;
        }

        if (startUtc == null && request.Channel == SlotChannel.Clinic && IsOffered(request, session, sessionDate))
        {
            return GetUntimedSlot(request, new Occurrence(request, session, sessionDate));
        }

        return GetSessionSlots(request, session, sessionDate).FirstOrDefault(s => s.StartUtc == startUtc);
    }

    /// <summary>
    /// Whether one more booking fits in the session. Online bookings leave the reserved places free.
    /// </summary>
    public static bool HasRoom(int limit, int reserved, IReadOnlyCollection<SlotBooking> sessionBookings, SlotChannel channel)
    {
        return sessionBookings.Count < limit &&
               (channel == SlotChannel.Clinic || sessionBookings.Count(b => !b.UsesReservedSlot) < limit - reserved);
    }

    /// <summary>
    /// Whether an available place is one of those that patients cannot book. In a session with times someone without one
    /// also takes such a place, so that the places can run out before the times do.
    /// </summary>
    public static bool IsClinicPlace(SlotRequest request, Slot slot)
    {
        return slot.UsesReservedSlot &&
               CountFreeClinicPlaces(
                   request, request.Sessions.Single(s => s.Id == slot.ScheduleSessionId), slot.SessionDate) > 0;
    }

    /// <summary>How many of the places that are kept for the clinic are left in the session of this date.</summary>
    public static int CountFreeClinicPlaces(SlotRequest request, ScheduleSession session, DateOnly date)
    {
        return session.ClinicReservedSlots - request.Bookings.Count(
            b => b.ScheduleSessionId == session.Id && b.SessionDate == date && b.UsesReservedSlot);
    }

    /// <summary>A local time taken for UTC would shift every comparison by hours.</summary>
    private static void CheckUtc(SlotRequest request)
    {
        var times = request.Bookings
            .SelectMany(b => new[] { b.StartUtc, b.BlockedUntilUtc })
            .Append(request.NowUtc);

        if (times.Any(t => t != null && t.Value.Kind != DateTimeKind.Utc))
        {
            throw new ArgumentException("NowUtc and the booking times must be of kind UTC.", nameof(request));
        }
    }

    private static bool IsOffered(SlotRequest request, ScheduleSession session, DateOnly date)
    {
        var branch = request.Branch;
        var service = request.Service;

        return session.BranchId == branch.Id &&
               branch.IsActive &&
               branch.IsPublished &&
               service.IsActive &&
               service.BranchIds.Contains(branch.Id) &&
               (session.Services.Count == 0 || session.Services.Any(s => s.ServiceId == service.Id)) &&
               session.OccursOn(date) &&
               (request.Channel == SlotChannel.Clinic || service.BookingEnabled && session.OnlineBookingEnabled);
    }

    private static IEnumerable<Slot> GetSessionSlots(SlotRequest request, ScheduleSession session, DateOnly date)
    {
        if (!IsOffered(request, session, date))
        {
            return [];
        }

        var occurrence = new Occurrence(request, session, date);

        return session.Mode == ScheduleMode.DailyCapacity
            ? [GetUntimedSlot(request, occurrence)]
            : GetTimedSlots(request, occurrence);
    }

    private static Slot GetUntimedSlot(SlotRequest request, Occurrence occurrence)
    {
        var session = occurrence.Session;
        var duration = TimeSpan.FromMinutes(request.Service.DurationMinutes);
        var isOnline = request.Channel == SlotChannel.Online;

        SlotUnavailableReason? reason = null;
        // Someone who walks in wants to be seen now, whatever was free earlier in the session
        if (occurrence.IsCancelled || occurrence.IsAbsentNow)
        {
            reason = SlotUnavailableReason.Away;
        }
        else if (occurrence.EndUtc <= request.NowUtc)
        {
            reason = SlotUnavailableReason.Past;
        }
        else if (isOnline && occurrence.StartUtc < request.NowUtc.AddMinutes(request.Settings.MinNoticeMinutes))
        {
            reason = SlotUnavailableReason.TooSoon;
        }
        else if (occurrence.IsBeyondHorizon(occurrence.Date))
        {
            reason = SlotUnavailableReason.BeyondHorizon;
        }
        else if (!occurrence.HasFreeTime(duration, occurrence.Breaks))
        {
            reason = SlotUnavailableReason.DoesNotFit;
        }
        else if (!occurrence.HasFreeTime(duration, occurrence.Breaks.Concat(occurrence.Away)))
        {
            reason = SlotUnavailableReason.Away;
        }
        else if (!HasRoom(occurrence.Limit, session.ClinicReservedSlots, occurrence.Bookings, request.PlacesFor))
        {
            reason = SlotUnavailableReason.Full;
        }

        return new Slot
        {
            Date = occurrence.Date,
            ScheduleSessionId = session.Id,
            SessionDate = occurrence.Date,
            // The clinic uses its reserved places first.
            UsesReservedSlot = request.PlacesFor == SlotChannel.Clinic &&
                               occurrence.Bookings.Count(b => b.UsesReservedSlot) < session.ClinicReservedSlots,
            Reason = reason
        };
    }

    private static IEnumerable<Slot> GetTimedSlots(SlotRequest request, Occurrence occurrence)
    {
        var session = occurrence.Session;
        var isOnline = request.Channel == SlotChannel.Online;
        var duration = TimeSpan.FromMinutes(request.Service.DurationMinutes);
        var buffer = TimeSpan.FromMinutes(request.Service.BufferMinutes);

        var places = occurrence.Places;
        var reserved = Math.Min(session.ClinicReservedSlots, places.Count);
        var reservedFromUtc = reserved > 0 ? places[places.Count - reserved].Utc : DateTime.MaxValue;

        foreach (var (local, startUtc) in places)
        {
            var endUtc = startUtc + duration;
            var blockedUntilUtc = endUtc + buffer;
            var date = DateOnly.FromDateTime(local);

            SlotUnavailableReason? reason = null;
            if (occurrence.IsCancelled)
            {
                reason = SlotUnavailableReason.Away;
            }
            else if (startUtc < request.NowUtc)
            {
                reason = SlotUnavailableReason.Past;
            }
            else if (isOnline && startUtc < request.NowUtc.AddMinutes(request.Settings.MinNoticeMinutes))
            {
                reason = SlotUnavailableReason.TooSoon;
            }
            else if (occurrence.IsBeyondHorizon(date))
            {
                reason = SlotUnavailableReason.BeyondHorizon;
            }
            else if (endUtc > occurrence.EndUtc)
            {
                reason = SlotUnavailableReason.DoesNotFit;
            }
            else if (occurrence.Breaks.Any(b => b.Overlaps(startUtc, endUtc)))
            {
                reason = SlotUnavailableReason.Break;
            }
            else if (occurrence.Away.Any(a => a.Overlaps(startUtc, endUtc)))
            {
                reason = SlotUnavailableReason.Away;
            }
            // All branches, and the buffers count.
            else if (request.Bookings.Any(b => startUtc < b.BlockedUntilUtc && b.StartUtc < blockedUntilUtc))
            {
                reason = SlotUnavailableReason.Busy;
            }
            // The buffer may not take a reserved place either. Reservation is per session, so it may still
            // reach into a reserved place of the next session.
            else if (request.PlacesFor == SlotChannel.Online && blockedUntilUtc > reservedFromUtc)
            {
                reason = SlotUnavailableReason.Reserved;
            }
            else if (!HasRoom(occurrence.Limit, session.ClinicReservedSlots, occurrence.Bookings, request.PlacesFor))
            {
                reason = SlotUnavailableReason.Full;
            }

            yield return new Slot
            {
                Date = date,
                ScheduleSessionId = session.Id,
                SessionDate = occurrence.Date,
                StartTime = TimeOnly.FromDateTime(local),
                StartUtc = startUtc,
                EndUtc = endUtc,
                BlockedUntilUtc = blockedUntilUtc,
                UsesReservedSlot = startUtc >= reservedFromUtc,
                Reason = reason
            };
        }
    }

    /// <summary>The UTC times a leave or closure with times takes from the session of this date.</summary>
    internal static IEnumerable<(DateTime From, DateTime To)> GetAwayPeriods(ScheduleException exception, ScheduleSession session, DateOnly date)
    {
        var start = exception.StartTime.Value;
        var length = exception.EndTime.Value - start;

        // For one session the dates and times are read like its breaks. Otherwise they are calendar times,
        // so the neighbouring days can reach into the session too.
        IEnumerable<DateTime> localStarts;
        if (exception.ScheduleSessionId == null)
        {
            localStarts = new[] { date.AddDays(-1), date, date.AddDays(1) }
                .Where(d => d >= exception.FromDate && d <= exception.ToDate)
                .Select(d => d.ToDateTime(start));
        }
        else if (date >= exception.FromDate && date <= exception.ToDate)
        {
            // The period may start after the session does, or before it: a day earlier.
            var sessionStart = date.ToDateTime(session.StartTime);
            var later = sessionStart + (start - session.StartTime);
            localStarts = new[] { later.AddDays(-1), later }
                .Where(s => s < sessionStart + session.Length && s + length > sessionStart);
        }
        else
        {
            localStarts = [];
        }

        return localStarts.Select(s => (EgyptTime.ToUtcBoundary(s), EgyptTime.ToUtcBoundary(s + length)));
    }

    private readonly record struct Period(DateTime From, DateTime To)
    {
        public bool Overlaps(DateTime from, DateTime to) => From < to && from < To;
    }

    /// <summary>A session on one date, with its times in UTC.</summary>
    private sealed class Occurrence
    {
        private readonly DateOnly _lastBookableDate;

        public ScheduleSession Session { get; }
        public DateOnly Date { get; }
        public DateTime LocalStart { get; }
        public DateTime StartUtc { get; }
        public DateTime EndUtc { get; }
        /// <summary>Start times of the session. Times skipped in spring are not places.</summary>
        public IReadOnlyList<(DateTime Local, DateTime Utc)> Places { get; }

        /// <summary>How many bookings the session takes.</summary>
        public int Limit { get; }

        public IReadOnlyList<Period> Breaks { get; }
        public IReadOnlyList<Period> Away { get; }
        public bool IsCancelled { get; }

        /// <summary>The doctor had to leave this session and is not back.</summary>
        public bool IsAbsentNow { get; }
        public IReadOnlyCollection<SlotBooking> Bookings { get; }

        public Occurrence(SlotRequest request, ScheduleSession session, DateOnly date)
        {
            Session = session;
            Date = date;
            LocalStart = date.ToDateTime(session.StartTime);
            StartUtc = EgyptTime.ToUtcBoundary(LocalStart);
            EndUtc = EgyptTime.ToUtcBoundary(LocalStart + session.Length);
            _lastBookableDate = EgyptTime.Today(request.NowUtc).AddDays(request.Settings.MaxDaysAhead);

            Places = session.GetPlaceOffsets()
                .Select(offset => LocalStart + offset)
                .Select(local => (Local: local, Utc: EgyptTime.ToUtc(local)))
                .Where(p => p.Utc != null)
                .Select(p => (p.Local, p.Utc.Value))
                .ToList();
            Limit = session.Mode == ScheduleMode.Duration ? Places.Count : session.Capacity ?? 0;

            Breaks = session.Breaks
                .Select(session.GetOffsets)
                .Select(b => ToPeriod(LocalStart + b.From, LocalStart + b.To))
                .Where(p => p.From < p.To)
                .ToList();

            var absences = request.Absences
                .Where(a => a.AppliesTo(session.BranchId, session.Id) && a.Overlaps(StartUtc, EndUtc)).ToList();

            Away = request.Exceptions
                .Where(e => e.StartTime != null && e.AppliesTo(session))
                .SelectMany(e => GetAwayPeriods(e, session, date))
                .Concat(absences.Select(a => (From: a.FromUtc, To: a.ToUtc)))
                .Select(p => new Period(p.From, p.To))
                .Where(p => p.From < p.To)
                .ToList();

            // Nobody in a session without times knows when they are seen, so until the doctor is back it takes no one
            IsCancelled = request.Exceptions.Any(e => e.Cancels(session, date)) ||
                          session.Mode == ScheduleMode.DailyCapacity && absences.Any(a => a.ToUtc > request.NowUtc);
            IsAbsentNow = absences.Any(a => a.FromUtc <= request.NowUtc && request.NowUtc < a.ToUtc);

            Bookings = request.Bookings
                .Where(b => b.ScheduleSessionId == session.Id && b.SessionDate == date)
                .ToList();
        }

        public bool IsBeyondHorizon(DateOnly date) => date > _lastBookableDate;

        /// <summary>Whether the session still has a stretch this long outside the blocked periods.</summary>
        public bool HasFreeTime(TimeSpan length, IEnumerable<Period> blocked)
        {
            var from = StartUtc;
            foreach (var period in blocked.OrderBy(p => p.From))
            {
                if (period.From - from >= length && from + length <= EndUtc)
                {
                    return true;
                }

                from = period.To > from ? period.To : from;
            }

            return EndUtc - from >= length;
        }

        private static Period ToPeriod(DateTime localFrom, DateTime localTo)
        {
            return new Period(EgyptTime.ToUtcBoundary(localFrom), EgyptTime.ToUtcBoundary(localTo));
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace Nabda.Queue;

/// <param name="AppointmentStart">Null for a walk-in and in a session without times.</param>
public record QueuedPatient(QueueEntry Entry, bool IsWalkIn, DateTime? AppointmentStart);

/// <summary>Who is next in one session.</summary>
public static class QueueOrder
{
    /// <summary>How many others are called before a patient who did not answer is called again.</summary>
    public const int CallsBeforeSecondTry = 2;

    private enum Turn
    {
        Urgent,
        SecondTry,
        Due,
        WalkIn,
        Early,

        /// <summary>Did not answer just now.</summary>
        Skipped
    }

    /// <summary>
    /// The patients who can be called, first one first. Those with an appointment go by its time, and by their arrival
    /// if they came later than <paramref name="lateAfterMinutes"/>. Walk-ins go by arrival, after the appointments
    /// whose time has come.
    /// </summary>
    /// <param name="queue">Everyone in the queue, also those who have been seen: they tell who was called since.</param>
    public static IReadOnlyList<QueuedPatient> GetWaiting(
        IReadOnlyCollection<QueuedPatient> queue, int lateAfterMinutes, DateTime now)
    {
        return queue
            .Where(p => p.Entry.Status is QueueStatus.Waiting or QueueStatus.Skipped)
            .Select(p => (Patient: p, Key: GetKey(p, queue, lateAfterMinutes, now)))
            .OrderBy(p => p.Key.Turn).ThenBy(p => p.Key.Time).ThenBy(p => p.Patient.Entry.QueueNumber)
            .Select(p => p.Patient)
            .ToList();
    }

    private static (Turn Turn, DateTime Time) GetKey(
        QueuedPatient patient, IReadOnlyCollection<QueuedPatient> queue, int lateAfterMinutes, DateTime now)
    {
        var entry = patient.Entry;
        if (entry.Status == QueueStatus.Skipped)
        {
            var calledSince = queue.Count(p => p.Entry.Id != entry.Id && p.Entry.CalledTime > entry.SkippedTime);

            return (calledSince >= CallsBeforeSecondTry ? Turn.SecondTry : Turn.Skipped, entry.SkippedTime.Value);
        }

        if (entry.IsUrgent)
        {
            return (Turn.Urgent, entry.CheckInTime);
        }

        if (patient.IsWalkIn)
        {
            return (Turn.WalkIn, entry.CheckInTime);
        }

        var start = patient.AppointmentStart;
        if (start == null || entry.CheckInTime > start.Value.AddMinutes(lateAfterMinutes))
        {
            return (Turn.Due, entry.CheckInTime);
        }

        return (start <= now ? Turn.Due : Turn.Early, start.Value);
    }
}

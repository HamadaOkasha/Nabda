using Abp.Dependency;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace Nabda.Bookings;

/// <summary>
/// Makes the requests of one instance for the same doctor and date wait in memory, so that they do not each hold a
/// database connection while waiting. It only saves resources: correctness never depends on it.
/// </summary>
public interface IBookingGate
{
    /// <returns>Dispose to leave. Null if the wait was too long.</returns>
    Task<IDisposable> EnterAsync(int doctorId, IReadOnlyList<DateOnly> orderedDates);
}

public class BookingGate : IBookingGate, ISingletonDependency
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private readonly Dictionary<(int DoctorId, DateOnly Date), Door> _doors = new();

    public async Task<IDisposable> EnterAsync(int doctorId, IReadOnlyList<DateOnly> orderedDates)
    {
        var entry = new Entry(this);
        var waited = Stopwatch.StartNew();

        foreach (var date in orderedDates)
        {
            var key = (doctorId, date);
            Door door;
            lock (_doors)
            {
                if (!_doors.TryGetValue(key, out door))
                {
                    _doors[key] = door = new Door();
                }

                door.Users++;
            }

            var left = Timeout - waited.Elapsed;
            var entered = await door.Semaphore.WaitAsync(left > TimeSpan.Zero ? left : TimeSpan.Zero);
            entry.Doors.Add((key, door, entered));

            if (!entered)
            {
                entry.Dispose();
                return null;
            }
        }

        return entry;
    }

    private sealed class Door
    {
        public readonly SemaphoreSlim Semaphore = new(1, 1);

        /// <summary>Holding or waiting. The door is forgotten when nobody is.</summary>
        public int Users;
    }

    private sealed class Entry : IDisposable
    {
        private readonly BookingGate _gate;

        public List<((int, DateOnly) Key, Door Door, bool Entered)> Doors { get; } = new();

        public Entry(BookingGate gate)
        {
            _gate = gate;
        }

        public void Dispose()
        {
            foreach (var (key, door, entered) in Doors)
            {
                if (entered)
                {
                    door.Semaphore.Release();
                }

                lock (_gate._doors)
                {
                    if (--door.Users == 0)
                    {
                        _gate._doors.Remove(key);
                    }
                }
            }

            Doors.Clear();
        }
    }
}

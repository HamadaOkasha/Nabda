using Abp.Timing;
using Nabda.Bookings;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

public class DoubleBooking_Tests : BookingSqlTestBase, IDisposable
{
    private const int Attempts = 200;
    private const string Booked = "Booked";

    public DoubleBooking_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
    }

    public void Dispose()
    {
        TestConnectionStringResolver.MaxPoolSize = null;
    }

    public enum Times
    {
        Same,

        /// <summary>10:00 and 10:15 for 30 minutes: the unique index cannot help.</summary>
        Overlapping,

        /// <summary>
        /// A Monday session at 23:45 and a Tuesday session at 00:00: only the date that the first one runs into makes
        /// them share a lock.
        /// </summary>
        AroundMidnight
    }

    [Theory]
    [InlineData(Times.Same, false)]
    [InlineData(Times.Same, true)]
    [InlineData(Times.Overlapping, false)]
    [InlineData(Times.Overlapping, true)]
    [InlineData(Times.AroundMidnight, false)]
    public async Task The_Lock_Alone_Should_Let_One_Of_Many_Parallel_Attempts_Book(Times times, bool asHold)
    {
        // Everybody is let through to the database at once, without gate or quick check
        TestConnectionStringResolver.MaxPoolSize = Attempts + 50;
        var clinic = await CreateClinicAsync();
        var wishes = times switch
        {
            Times.Same => new[] { At(Monday, 10) },
            Times.Overlapping => new[] { At(Monday, 10), At(Monday, 10, 15) },
            _ => new[] { At(Monday, 23, 45), At(Tuesday, 0, 0) }
        };

        var results = await AllAtOnceAsync(clinic, i =>
        {
            var wish = wishes[i % wishes.Length];
            return Transaction(gate: false).RunOnceAsync(Request(wish), clinic.DoctorId, wish.Dates,
                context => SaveAsync(clinic, wish, context, asHold));
        });

        results.Count(r => r == Booked).ShouldBe(1);
        results.ShouldAllBe(r => r == Booked || r == nameof(BookingRefusal.SlotTaken) || r == nameof(BookingRefusal.TryAgain));
        (await CountAsync<Appointment>(clinic)).ShouldBe(asHold ? 0 : 1);
        (await CountAsync<AppointmentHold>(clinic)).ShouldBe(asHold ? 1 : 0);
        (await CountAsync<AppointmentStatusHistory>(clinic)).ShouldBe(asHold ? 0 : 1);
    }

    [Fact]
    public async Task The_Index_Alone_Should_Refuse_A_Second_Appointment_With_The_Same_Start()
    {
        TestConnectionStringResolver.MaxPoolSize = Attempts + 50;
        var clinic = await CreateClinicAsync();
        var wish = At(Monday, 10);

        // No lock, and no manager, so no look for an overlap
        var results = await AllAtOnceAsync(clinic, _ => Transaction(gate: false, appLock: new Tests.FakeAppLock())
            .RunAsync(clinic.DoctorId, wish.Dates, async _ =>
            {
                var db = await ContextAsync();
                var appointment = NewAppointment(clinic, wish);
                appointment.Number = Guid.NewGuid().ToString("N")[..Appointment.NumberLength];
                db.Add(appointment);
                await db.SaveChangesAsync();
                return true;
            }));

        results.Count(r => r == Booked).ShouldBe(1);
        results.Count(r => r == nameof(BookingRefusal.SlotTaken)).ShouldBe(Attempts - 1);
        (await CountAsync<Appointment>(clinic)).ShouldBe(1);
    }

    [Fact]
    public async Task Waiting_Requests_Should_Leave_Connections_For_Other_Clinics()
    {
        var clinic = await CreateClinicAsync();
        var other = await CreateClinicAsync();
        var wish = At(Monday, 10);
        var winnerInside = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        Task<string> BookAsync(Func<Task> pause = null) => Task.Run(async () =>
        {
            using var session = ActFor(clinic);
            return await OutcomeAsync(() => Transaction().RunOnceAsync(Request(wish), clinic.DoctorId, wish.Dates,
                async context =>
                {
                    var result = await SaveAsync(clinic, wish, context);
                    await (pause?.Invoke() ?? Task.CompletedTask);
                    return result;
                },
                () => IsTakenAsync(wish, Clock.Now)));
        });

        var winner = BookAsync(() =>
        {
            winnerInside.SetResult();
            return release.Task;
        });
        await winnerInside.Task.WaitAsync(Deadline);
        var others = Enumerable.Range(1, Attempts - 1).Select(_ => BookAsync()).ToList();
        await Task.Delay(500);

        // Well before the others give up waiting, and with the default pool of 100 connections
        using (ActFor(other))
        {
            var theirs = At(Monday, 10);
            await Transaction()
                .RunAsync(other.DoctorId, theirs.Dates, context => SaveAsync(other, theirs, context))
                .WaitAsync(TimeSpan.FromSeconds(3));
        }

        release.SetResult();
        var results = await Task.WhenAll(others.Append(winner)).WaitAsync(Deadline);

        results.Count(r => r == Booked).ShouldBe(1);
        results.ShouldAllBe(r => r == Booked || r == nameof(BookingRefusal.SlotTaken) || r == nameof(BookingRefusal.TryAgain));
        (await CountAsync<Appointment>(clinic)).ShouldBe(1);
        (await CountAsync<Appointment>(other)).ShouldBe(1);
    }

    private static IdempotentRequest Request(Wish wish)
    {
        return new IdempotentRequest("Book", Guid.NewGuid(), wish);
    }

    private static async Task<string> OutcomeAsync(Func<Task> booking)
    {
        try
        {
            await booking();
            return Booked;
        }
        catch (BookingRefusedException exception)
        {
            return exception.Refusal.ToString();
        }
    }

    /// <summary>Releases all attempts together. Any error but a refusal fails the test.</summary>
    private async Task<IReadOnlyList<string>> AllAtOnceAsync(Clinic clinic, Func<int, Task> book)
    {
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = Enumerable.Range(0, Attempts).Select(i => Task.Run(async () =>
        {
            await start.Task;
            using var session = ActFor(clinic);
            return await OutcomeAsync(() => book(i));
        })).ToList();

        start.SetResult();

        return await Task.WhenAll(attempts).WaitAsync(Deadline);
    }
}

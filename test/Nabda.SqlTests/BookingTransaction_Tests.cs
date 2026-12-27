using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Login;
using Nabda.Bookings;
using Nabda.Locking;
using Nabda.Services;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

public class BookingTransaction_Tests : BookingSqlTestBase
{
    public BookingTransaction_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
    }

    /// <summary>Two row locks, or two application locks, taken in opposite order.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_Deadlock_Should_Repeat_The_Work_In_A_New_Transaction(bool applicationLocks)
    {
        var clinic = await CreateClinicAsync();
        var second = await InClinicAsync(clinic, async context =>
        {
            var service = new Service
            {
                TenantId = clinic.TenantId, OwnerDoctorId = clinic.DoctorId, NameAr = "b",
                Type = ServiceType.Consultation, DurationMinutes = 30
            };
            context.Add(service);
            await context.SaveChangesAsync();
            return service.Id;
        });
        var bothHoldOne = new Rendezvous(2);
        var runs = 0;

        async Task AddMinuteAsync(int serviceId)
        {
            if (applicationLocks)
            {
                await Resolve<IAppLock>().AcquireAsync($"Test:{clinic.TenantId}:{serviceId}");
            }

            // One statement: reading first and writing after could lose the other booking's change
            var context = await ContextAsync();
            await context.Services.Where(s => s.Id == serviceId)
                .ExecuteUpdateAsync(set => set.SetProperty(s => s.DurationMinutes, s => s.DurationMinutes + 1));
        }

        // Different dates, so that the booking locks let both run
        Task Change(DateOnly date, int first, int then) => Task.Run(async () =>
        {
            using var session = ActFor(clinic);
            var attempt = 0;
            await Transaction().RunAsync(clinic.DoctorId, new[] { date }, async _ =>
            {
                System.Threading.Interlocked.Increment(ref runs);
                await AddMinuteAsync(first);
                if (attempt++ == 0)
                {
                    await bothHoldOne.ArriveAsync();
                }

                await AddMinuteAsync(then);
                return true;
            });
        });

        await Task.WhenAll(Change(Monday, clinic.ServiceId, second), Change(Tuesday, second, clinic.ServiceId))
            .WaitAsync(Deadline);

        runs.ShouldBe(3);
        var minutes = await InClinicAsync(clinic, context => context.Services.Select(s => s.DurationMinutes).ToListAsync());
        minutes.ShouldBe(new[] { 32, 32 }); // Nothing of the lost attempt stayed
    }

    [Fact]
    public async Task Should_Give_Up_After_Repeated_Deadlocks()
    {
        var clinic = await CreateClinicAsync();
        using var session = ActFor(clinic);
        var runs = 0;

        var exception = await Should.ThrowAsync<BookingRefusedException>(() =>
            Transaction().RunAsync<bool>(clinic.DoctorId, new[] { Monday }, _ =>
            {
                runs++;
                throw new AppLockDeadlockException("again");
            }));

        exception.Refusal.ShouldBe(BookingRefusal.TryAgain);
        runs.ShouldBe(1 + BookingTransaction.MaxDeadlockRetries);
    }

    [Fact]
    public async Task A_Deadlock_In_The_Quick_Check_Should_Leave_The_Decision_To_The_Work()
    {
        var clinic = await CreateClinicAsync();
        using var session = ActFor(clinic);

        var result = await Transaction().RunAsync(clinic.DoctorId, new[] { Monday }, _ => Task.FromResult("ran"),
            () => throw new AppLockDeadlockException("quick check"));

        result.ShouldBe("ran");
    }

    [Theory]
    [InlineData(BookingTransaction.MaxDeadlockRetries, true)]
    [InlineData(BookingTransaction.MaxDeadlockRetries + 1, false)]
    public async Task A_Deadlock_While_Looking_Up_The_Key_Should_Be_Retried(int deadlocks, bool succeeds)
    {
        var clinic = await CreateClinicAsync();
        using var session = ActFor(clinic);
        Task<string> Run() => Transaction().RunOnceAsync(
            new IdempotentRequest("Book", Guid.NewGuid(), "body"), clinic.DoctorId, new[] { Monday },
            _ => Task.FromResult("ran"));

        TestDeadlocks.Instance.Table = "IdempotencyRecords";
        TestDeadlocks.Instance.Remaining = deadlocks;
        try
        {
            if (succeeds)
            {
                (await Run()).ShouldBe("ran");
            }
            else
            {
                (await Should.ThrowAsync<BookingRefusedException>(Run)).Refusal.ShouldBe(BookingRefusal.TryAgain);
            }

            TestDeadlocks.Instance.Remaining.ShouldBe(0);
        }
        finally
        {
            TestDeadlocks.Instance.Remaining = 0;
        }
    }

    [Fact]
    public async Task An_Empty_Key_Should_Be_Refused()
    {
        var clinic = await CreateClinicAsync();
        using var session = ActFor(clinic);

        await Should.ThrowAsync<Abp.Runtime.Validation.AbpValidationException>(() => Transaction().RunOnceAsync(
            new IdempotentRequest("Book", Guid.Empty, "body"), clinic.DoctorId, new[] { Monday },
            _ => Task.FromResult("ran")));
    }

    [Fact]
    public async Task Should_Wait_For_A_Setup_Change_Before_Locking_The_Dates()
    {
        var clinic = await CreateClinicAsync();
        using var session = ActFor(clinic);
        var changing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var setup = Task.Run(() => InUnitOfWorkAsync(async () =>
        {
            await Resolve<IAppLock>().AcquireAsync(AppLockNames.Doctor(clinic.DoctorId));
            changing.SetResult();
            await release.Task;
        }));
        await changing.Task.WaitAsync(Deadline);

        DateTime? ran = null;
        var booking = Task.Run(() => Transaction().RunAsync(clinic.DoctorId, new[] { Monday }, context =>
        {
            ran = context.Now;
            return Task.FromResult(true);
        }));

        await InUnitOfWorkAsync(async () =>
        {
            while (await SqlAppLock.CountWaitingAsync(
                       Resolve<Abp.EntityFrameworkCore.IDbContextProvider<EntityFrameworkCore.NabdaDbContext>>()) == 0)
            {
                booking.IsCompleted.ShouldBeFalse("the booking did not wait for the setup change");
                await Task.Delay(20);
            }

            // The waiting booking has not taken the date yet
            await Resolve<IAppLock>().AcquireAsync(
                BookingTransaction.DateLockName(clinic.TenantId, Monday), TimeSpan.FromSeconds(1));
        });
        ran.ShouldBeNull();

        var released = Clock.Now;
        release.SetResult();
        await Task.WhenAll(setup, booking).WaitAsync(Deadline);

        ran.Value.ShouldBeGreaterThanOrEqualTo(released); // The time is read after the locks
    }

    [Fact]
    public async Task Should_Take_The_Doctor_Shared_And_Then_The_Dates_Earliest_First()
    {
        var clinic = await CreateClinicAsync();
        using var session = ActFor(clinic);
        var appLock = new RecordingAppLock(Resolve<IAppLock>());

        await Transaction(appLock: appLock)
            .RunAsync(clinic.DoctorId, new[] { Tuesday, Monday, Tuesday }, _ => Task.FromResult(true));

        appLock.Taken.ShouldBe(new[]
        {
            $"shared Doctor:{clinic.DoctorId}",
            $"Booking:{clinic.TenantId}:2030-01-07",
            $"Booking:{clinic.TenantId}:2030-01-08"
        });
    }

    [Fact]
    public async Task A_Lock_That_Is_Not_Free_In_Time_Should_Refuse()
    {
        var clinic = await CreateClinicAsync();
        using var session = ActFor(clinic);

        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var holder = Task.Run(() => InUnitOfWorkAsync(async () =>
        {
            await Resolve<IAppLock>().AcquireAsync(BookingTransaction.DateLockName(clinic.TenantId, Monday));
            held.SetResult();
            await release.Task;
        }));
        await held.Task.WaitAsync(Deadline);

        var exception = await Should.ThrowAsync<BookingRefusedException>(() => Transaction()
            .RunAsync<bool>(clinic.DoctorId, new[] { Monday }, _ => throw new InvalidOperationException("ran")));

        exception.Refusal.ShouldBe(BookingRefusal.TryAgain);
        release.SetResult();
        await holder.WaitAsync(Deadline);
    }

    [Fact]
    public async Task Should_Refuse_Times_Outside_The_Locked_Dates_A_Callers_Transaction_And_Another_Doctor()
    {
        var clinic = await CreateClinicAsync();
        var other = await CreateClinicAsync();
        using var session = ActFor(clinic);
        var acrossMidnight = At(Monday, 23, 45);

        var exception = await Should.ThrowAsync<BookingRefusedException>(() => Transaction().RunAsync(
            clinic.DoctorId, new[] { Monday }, context => SaveAsync(clinic, acrossMidnight, context)));
        exception.Refusal.ShouldBe(BookingRefusal.TryAgain);

        await InUnitOfWorkAsync(() => Should.ThrowAsync<InvalidOperationException>(() =>
            Transaction().RunAsync(clinic.DoctorId, new[] { Monday }, _ => Task.FromResult(true))));

        await Should.ThrowAsync<EntityNotFoundException>(() =>
            Transaction().RunAsync(other.DoctorId, new[] { Monday }, _ => Task.FromResult(true)));
    }

    [Fact]
    public async Task A_Repeated_Key_Should_Return_The_First_Result_And_Refuse_Another_Body()
    {
        var clinic = await CreateClinicAsync();
        using var session = ActFor(clinic);
        var wish = At(Monday, 10);
        var key = Guid.NewGuid();
        Task<string> Hold(Wish asked) => Transaction().RunOnceAsync(
            new IdempotentRequest("Hold", key, asked), clinic.DoctorId, asked.Dates,
            context => SaveAsync(clinic, asked, context, asHold: true),
            () => IsTakenAsync(asked, Clock.Now));

        var first = await Hold(wish);
        // Its own hold takes the time: the repeat must not be told so
        (await Hold(wish)).ShouldBe(first);

        (await Should.ThrowAsync<BookingRefusedException>(() => Hold(wish with { Phone = "+201009999999" })))
            .Refusal.ShouldBe(BookingRefusal.KeyReused);
        (await Should.ThrowAsync<BookingRefusedException>(() => Hold(At(Monday, 12))))
            .Refusal.ShouldBe(BookingRefusal.KeyReused);
        (await CountAsync<AppointmentHold>(clinic)).ShouldBe(1);

        // The token of the repeated answer is the one whose hash was stored
        var stored = await InClinicAsync(clinic, context => context.AppointmentHolds.SingleAsync());
        stored.PublicId.ToString().ShouldBe(first);
        stored.TokenHash.ShouldBe(SecretToken.Hash(Resolve<HoldTokens>().Create(stored.PublicId)));
    }

    [Fact]
    public async Task The_Same_Key_In_Another_Clinic_Or_Operation_Should_Be_Another_Request_And_A_Failure_Should_Not_Count()
    {
        var clinic = await CreateClinicAsync();
        var other = await CreateClinicAsync();
        var key = Guid.NewGuid();

        async Task<string> Run(Clinic in_, string operation, Func<string> result)
        {
            using var session = ActFor(in_);
            return await Transaction().RunOnceAsync(
                new IdempotentRequest(operation, key, "body"), in_.DoctorId, new[] { Monday },
                _ => Task.FromResult(result()));
        }

        await Should.ThrowAsync<InvalidOperationException>(
            () => Run(clinic, "Hold", () => throw new InvalidOperationException("failed")));
        (await Run(clinic, "Hold", () => "1")).ShouldBe("1");
        (await Run(clinic, "Book", () => "2")).ShouldBe("2");
        (await Run(other, "Hold", () => "3")).ShouldBe("3");
    }

    /// <summary>
    /// Two requests of one key at the same moment. With the real lock the second finds the record; without any lock the
    /// unique key stops it and it reads the winner.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Parallel_Requests_With_One_Key_Should_Get_One_Result(bool locked)
    {
        var clinic = await CreateClinicAsync();
        var request = new IdempotentRequest("Book", Guid.NewGuid(), "body");
        var bothInside = new Rendezvous(2);
        var runs = 0;

        Task<string> Run() => Task.Run(async () =>
        {
            using var session = ActFor(clinic);
            return await Transaction(gate: false, appLock: locked ? null : new Tests.FakeAppLock()).RunOnceAsync(
                request, clinic.DoctorId, new[] { Monday },
                async _ =>
                {
                    System.Threading.Interlocked.Increment(ref runs);
                    if (!locked)
                    {
                        await bothInside.ArriveAsync();
                    }

                    return Guid.NewGuid().ToString();
                });
        });

        var results = await Task.WhenAll(Run(), Run()).WaitAsync(Deadline);

        results[0].ShouldBe(results[1]);
        runs.ShouldBe(locked ? 1 : 2);
    }

    private class RecordingAppLock : IAppLock
    {
        private readonly IAppLock _inner;

        public List<string> Taken { get; } = new();

        public RecordingAppLock(IAppLock inner)
        {
            _inner = inner;
        }

        public Task AcquireAsync(string name, TimeSpan? timeout = null)
        {
            Taken.Add(name);
            return _inner.AcquireAsync(name, timeout);
        }

        public Task AcquireSharedAsync(string name, TimeSpan? timeout = null)
        {
            Taken.Add("shared " + name);
            return _inner.AcquireSharedAsync(name, timeout);
        }
    }
}

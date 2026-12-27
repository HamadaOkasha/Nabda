using Abp.Domain.Entities;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Bookings;
using Nabda.Branches;
using Nabda.Doctors;
using Nabda.Files;
using Nabda.Scheduling;
using Nabda.Services;
using Nabda.Timing;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

/// <summary>Booking as patients and staff do it, with all the rules, on a real database.</summary>
public class BookingManager_Tests : BookingSqlTestBase
{
    private const string Phone = "01012345678";

    public BookingManager_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
    }

    private BookingManager Bookings => Resolve<BookingManager>();

    [Fact]
    public async Task A_Hold_Should_Become_An_Appointment_At_The_Price_That_Was_Shown()
    {
        var clinic = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        var (holdKey, confirmKey) = (Guid.NewGuid(), Guid.NewGuid());

        var hold = await Bookings.HoldAsync(holdKey, Choice(clinic, 10), Phone);
        hold.StartTime.ShouldBe(new TimeOnly(10, 0));
        hold.Price.ShouldBe(100);
        // The same request gets the same hold, and the same token
        (await Bookings.HoldAsync(holdKey, Choice(clinic, 10), Phone)).ShouldBe(hold);
        await RefusedAsync(BookingRefusal.SlotTaken, () => HoldAsync(clinic, 10));
        await RefusedAsync(BookingRefusal.SlotTaken, () => HoldAsync(clinic, 10, 15));

        await InClinicAsync(clinic, async context =>
        {
            var service = await context.Services.SingleAsync();
            service.Price = 150;
            service.NameAr = "جديد";
            service.DurationMinutes = 45;
            // Less notice than when it was held
            (await context.DoctorSettings.SingleAsync()).MinNoticeMinutes = 10_000_000;
            return true;
        });
        var number = await Bookings.ConfirmHoldAsync(confirmKey, hold.PublicId, hold.Token);
        (await Bookings.ConfirmHoldAsync(confirmKey, hold.PublicId, hold.Token)).ShouldBe(number);
        await RefusedAsync(BookingRefusal.HoldExpired,
            () => Bookings.ConfirmHoldAsync(Guid.NewGuid(), hold.PublicId, hold.Token));

        var appointment = await InClinicAsync(clinic, context => context.Appointments.AsNoTracking().SingleAsync());
        appointment.Number.ShouldBe(number);
        appointment.Price.ShouldBe(100);
        appointment.ServiceName.ShouldBe("جديد");
        appointment.Status.ShouldBe(AppointmentStatus.Pending);
        appointment.Source.ShouldBe(AppointmentSource.Online);
        appointment.LocalDate.ShouldBe(Monday);
        appointment.StartTime.ShouldBe(new TimeOnly(10, 0));
        appointment.EndTime.ShouldBe(new TimeOnly(10, 30));
        appointment.DurationMinutes.ShouldBe(30);
        appointment.CancellationDeadlineHours.ShouldBe(6);
    }

    [Theory]
    [InlineData(true, false, AppointmentStatus.Confirmed)]
    [InlineData(true, true, AppointmentStatus.Pending)]
    [InlineData(false, false, AppointmentStatus.Pending)]
    public async Task The_Clinic_Should_Decide_Whether_Bookings_Wait(
        bool autoConfirm, bool needsApproval, AppointmentStatus expected)
    {
        var clinic = await CreateOpenClinicAsync((service, settings) =>
        {
            service.NeedsApproval = needsApproval;
            settings.AutoConfirm = autoConfirm;
        });
        using var session = ActFor(clinic);

        var hold = await HoldAsync(clinic, 10);
        await Bookings.ConfirmHoldAsync(Guid.NewGuid(), hold.PublicId, hold.Token);

        (await InClinicAsync(clinic, context => context.Appointments.Select(a => a.Status).SingleAsync())).ShouldBe(expected);
    }

    [Fact]
    public async Task Only_The_Holder_Should_Use_A_Hold_And_Only_While_It_Lives()
    {
        var clinic = await CreateOpenClinicAsync();
        var other = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        var hold = await HoldAsync(clinic, 10);

        await Should.ThrowAsync<EntityNotFoundException>(
            () => Bookings.ConfirmHoldAsync(Guid.NewGuid(), hold.PublicId, hold.Token.Replace(hold.Token[0], 'x')));
        await Should.ThrowAsync<EntityNotFoundException>(() => Bookings.ReleaseHoldAsync(hold.PublicId, null));
        await Should.ThrowAsync<EntityNotFoundException>(() => Bookings.ReleaseHoldAsync(Guid.NewGuid(), hold.Token));
        using (ActFor(other))
        {
            await Should.ThrowAsync<EntityNotFoundException>(
                () => Bookings.ConfirmHoldAsync(Guid.NewGuid(), hold.PublicId, hold.Token));
        }

        await Bookings.ReleaseHoldAsync(hold.PublicId, hold.Token);
        await Bookings.ReleaseHoldAsync(hold.PublicId, hold.Token);
        await RefusedAsync(BookingRefusal.HoldExpired,
            () => Bookings.ConfirmHoldAsync(Guid.NewGuid(), hold.PublicId, hold.Token));

        var second = await HoldAsync(clinic, 10);
        await InClinicAsync(clinic, async context =>
        {
            (await context.AppointmentHolds.SingleAsync(h => h.PublicId == second.PublicId)).ExpiresAt =
                Clock.Now.AddSeconds(-1);
            return true;
        });
        await RefusedAsync(BookingRefusal.HoldExpired,
            () => Bookings.ConfirmHoldAsync(Guid.NewGuid(), second.PublicId, second.Token));
        await HoldAsync(clinic, 10);
        (await CountAsync<Appointment>(clinic)).ShouldBe(0);
    }

    [Fact]
    public async Task A_Hold_Should_Not_Survive_A_Leave_Or_A_Change_Of_The_Schedule()
    {
        var clinic = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        var hold = await HoldAsync(clinic, 10);

        await InClinicAsync(clinic, context =>
        {
            context.Add(new ScheduleException
            {
                TenantId = clinic.TenantId, OwnerDoctorId = clinic.DoctorId, FromDate = Monday, ToDate = Monday
            });
            return Task.FromResult(true);
        });

        await RefusedAsync(BookingRefusal.NotAvailable,
            () => Bookings.ConfirmHoldAsync(Guid.NewGuid(), hold.PublicId, hold.Token));
        await RefusedAsync(BookingRefusal.NotAvailable, () => HoldAsync(clinic, 12));
    }

    [Fact]
    public async Task What_Is_Not_Offered_Should_Be_Refused()
    {
        var clinic = await CreateOpenClinicAsync();
        var other = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        var good = Choice(clinic, 10);

        foreach (var choice in new[]
                 {
                     good with { StartUtc = good.StartUtc.Value.AddMinutes(5) },
                     good with { SessionDate = Tuesday, StartUtc = good.StartUtc.Value.AddDays(1) },
                     good with { StartUtc = null },
                     good with { ScheduleSessionId = other.SessionId },
                     Choice(clinic, 9),
                     Choice(clinic, 13, 45) // Ends after the session
                 })
        {
            await RefusedAsync(BookingRefusal.NotAvailable, () => Bookings.HoldAsync(Guid.NewGuid(), choice, Phone));
            await RefusedAsync(BookingRefusal.NotAvailable,
                () => Bookings.BookByClinicAsync(Guid.NewGuid(), choice, isWalkIn: false));
        }

        await Should.ThrowAsync<EntityNotFoundException>(
            () => Bookings.HoldAsync(Guid.NewGuid(), good with { BranchId = other.BranchId }, Phone));
        await Should.ThrowAsync<EntityNotFoundException>(
            () => Bookings.HoldAsync(Guid.NewGuid(), good with { ServiceId = other.ServiceId }, Phone));
        await Should.ThrowAsync<EntityNotFoundException>(
            () => Bookings.HoldAsync(Guid.NewGuid(), good with { DoctorId = other.DoctorId }, Phone));
        (await CountAsync<AppointmentHold>(clinic)).ShouldBe(0);
        (await CountAsync<Appointment>(clinic)).ShouldBe(0);
    }

    [Fact]
    public async Task A_Doctor_Who_Cannot_Be_Booked_Should_Get_No_Bookings()
    {
        var clinic = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        Task<Doctor> DoctorAsync(Nabda.EntityFrameworkCore.NabdaDbContext c) => c.Doctors.SingleAsync(d => d.Id == clinic.DoctorId);

        async Task CheckAsync(
            NotBookableReason reason, bool alsoForStaff, Func<Nabda.EntityFrameworkCore.NabdaDbContext, bool, Task> change)
        {
            await InClinicAsync(clinic, async c => { await change(c, true); return true; });
            (await ReasonAsync(clinic, SlotChannel.Online)).ShouldBe(reason);
            (await ReasonAsync(clinic, SlotChannel.Clinic)).ShouldBe(alsoForStaff ? reason : null);
            await RefusedAsync(BookingRefusal.NotAvailable, () => HoldAsync(clinic, 10));
            await InClinicAsync(clinic, async c => { await change(c, false); return true; });
            (await ReasonAsync(clinic, SlotChannel.Online)).ShouldBeNull();
        }

        await CheckAsync(NotBookableReason.AccountNotActive, true, async (c, on) =>
            (await DoctorAsync(c)).AccountStatus = on ? AccountStatus.Suspended : AccountStatus.Active);
        await CheckAsync(NotBookableReason.NotApproved, true, async (c, on) =>
            (await DoctorAsync(c)).VerificationStatus = on ? VerificationStatus.RequiresUpdate : VerificationStatus.Approved);
        await CheckAsync(NotBookableReason.AgreementNotAccepted, true, async (c, on) =>
            (await c.DoctorApplications.SingleAsync(a => a.DoctorId == clinic.DoctorId)).AgreementVersion = on ? null : "1");
        await CheckAsync(NotBookableReason.DocumentsNotValid, true, async (c, on) =>
            (await c.DoctorDocuments.SingleAsync(d => d.DoctorId == clinic.DoctorId && d.Type == DocumentType.SyndicateCard))
                .ExpiryDate = EgyptTime.Today(Clock.Now).AddDays(on ? -1 : 0));
        await CheckAsync(NotBookableReason.PageHidden, false, async (c, on) =>
            (await DoctorAsync(c)).HiddenAt = on ? Clock.Now : null);
        await CheckAsync(NotBookableReason.BookingPaused, false, async (c, on) =>
            (await c.DoctorSettings.SingleAsync()).BookingPaused = on);
        var ended = Resolve<TestSubscriptions>().Ended;
        await CheckAsync(NotBookableReason.NoSubscription, true, (_, on) => Task.FromResult(
            on ? ended.TryAdd(clinic.TenantId, true) : ended.TryRemove(clinic.TenantId, out var _)));

        await HoldAsync(clinic, 10);
    }

    [Fact]
    public async Task The_List_And_The_Booking_Should_Agree_And_See_Every_Branch()
    {
        var clinic = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        await HoldAsync(clinic, 10);
        await Bookings.BookByClinicAsync(Guid.NewGuid(), Choice(clinic, 12), isWalkIn: false);

        // The session moves away; another branch opens at the same time. The doctor is still busy at 10 and 12.
        var second = await InClinicAsync(clinic, async context =>
        {
            var first = await context.Branches.SingleAsync();
            var branch = new Branch
            {
                TenantId = clinic.TenantId, OwnerDoctorId = clinic.DoctorId, Name = "Second", Address = "Street",
                GeoUnitId = first.GeoUnitId, IsActive = true, IsPublished = true
            };
            context.Add(branch);
            (await context.ScheduleSessions.SingleAsync()).DayOfWeek = DayOfWeek.Wednesday;
            await context.SaveChangesAsync();
            var moved = new ScheduleSession
            {
                TenantId = clinic.TenantId, OwnerDoctorId = clinic.DoctorId, BranchId = branch.Id,
                DayOfWeek = DayOfWeek.Monday, StartTime = new TimeOnly(10, 0), EndTime = new TimeOnly(14, 0),
                SlotMinutes = 30, OnlineBookingEnabled = true, ValidFrom = new DateOnly(2026, 1, 1)
            };
            context.Add(moved);
            context.Add(new ServiceBranch
            {
                TenantId = clinic.TenantId, OwnerDoctorId = clinic.DoctorId, ServiceId = clinic.ServiceId, BranchId = branch.Id
            });
            await context.SaveChangesAsync();
            return clinic with { BranchId = branch.Id, SessionId = moved.Id };
        });

        var slots = await InUnitOfWorkAsync(() => Resolve<AvailabilityManager>().GetAsync(new AvailabilityQuery(
            clinic.DoctorId, second.BranchId, clinic.ServiceId, Monday, Monday.AddDays(6), SlotChannel.Online, Clock.Now)));

        slots.Count.ShouldBe(8);
        slots.Where(s => !s.IsAvailable).Select(s => (s.StartTime.Value.Hour, s.Reason.Value)).ShouldBe(new[]
        {
            (10, SlotUnavailableReason.Busy), (12, SlotUnavailableReason.Busy)
        });
        foreach (var slot in slots)
        {
            var choice = new SlotChoice(
                clinic.DoctorId, second.BranchId, clinic.ServiceId, slot.ScheduleSessionId, slot.SessionDate, slot.StartUtc);
            if (slot.IsAvailable)
            {
                await Bookings.HoldAsync(Guid.NewGuid(), choice, Phone);
            }
            else
            {
                await RefusedAsync(BookingRefusal.SlotTaken, () => Bookings.HoldAsync(Guid.NewGuid(), choice, Phone));
            }
        }
    }

    [Fact]
    public async Task A_Walk_In_Should_Need_A_Session_Of_Today_And_No_Time()
    {
        var clinic = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        var today = EgyptTime.Today(Clock.Now);
        await InClinicAsync(clinic, async context =>
        {
            var row = await context.ScheduleSessions.SingleAsync();
            row.DayOfWeek = today.DayOfWeek;
            (row.StartTime, row.EndTime) = (new TimeOnly(0, 0), new TimeOnly(23, 59));
            return true;
        });
        var choice = Choice(clinic, 10) with { SessionDate = today, StartUtc = null };

        await RefusedAsync(BookingRefusal.NotAvailable, () => Bookings.HoldAsync(Guid.NewGuid(), choice, Phone));
        await RefusedAsync(BookingRefusal.NotAvailable,
            () => Bookings.BookByClinicAsync(Guid.NewGuid(), choice, isWalkIn: false));
        await RefusedAsync(BookingRefusal.NotAvailable, () => Bookings.BookByClinicAsync(
            Guid.NewGuid(), choice with { SessionDate = today.AddDays(7) }, isWalkIn: true));

        await Bookings.BookByClinicAsync(Guid.NewGuid(), choice, isWalkIn: true);
        var appointment = await InClinicAsync(clinic, context => context.Appointments.AsNoTracking().SingleAsync());
        appointment.Source.ShouldBe(AppointmentSource.WalkIn);
        appointment.Status.ShouldBe(AppointmentStatus.Confirmed);
        appointment.StartUtc.ShouldBeNull();
        appointment.LocalDate.ShouldBe(today);
        appointment.Price.ShouldBe(100);
    }

    [Fact]
    public async Task Many_Patients_At_Once_Should_Leave_The_Places_Of_The_Clinic()
    {
        var clinic = await CreateOpenClinicAsync();
        await InClinicAsync(clinic, async context =>
        {
            var row = await context.ScheduleSessions.SingleAsync();
            (row.Mode, row.Capacity, row.ClinicReservedSlots) = (ScheduleMode.DailyCapacity, 10, 3);
            return true;
        });
        var choice = Choice(clinic, 10) with { StartUtc = null };

        var online = await AllAtOnceAsync(clinic, 200, () => Bookings.HoldAsync(Guid.NewGuid(), choice, Phone));
        online.Count(r => r == null).ShouldBe(7);
        online.ShouldAllBe(r => r == null || r == BookingRefusal.SlotTaken || r == BookingRefusal.TryAgain);

        var staff = await AllAtOnceAsync(clinic, 20, () => Bookings.BookByClinicAsync(Guid.NewGuid(), choice, isWalkIn: false));
        staff.Count(r => r == null).ShouldBe(3);
        (await CountAsync<AppointmentHold>(clinic)).ShouldBe(7);
        (await InClinicAsync(clinic, context => context.Appointments.CountAsync(a => a.UsesReservedSlot))).ShouldBe(3);
    }

    [Fact]
    public async Task Patients_And_Staff_Who_Want_The_Same_Time_Should_Get_It_Once()
    {
        var clinic = await CreateOpenClinicAsync();
        var turn = 0;

        var results = await AllAtOnceAsync(clinic, 200, () => System.Threading.Interlocked.Increment(ref turn) % 2 == 0
            ? Bookings.HoldAsync(Guid.NewGuid(), Choice(clinic, 10), Phone)
            : Bookings.BookByClinicAsync(Guid.NewGuid(), Choice(clinic, 10, 15), isWalkIn: false));

        results.Count(r => r == null).ShouldBe(1);
        results.ShouldAllBe(r => r == null || r == BookingRefusal.SlotTaken || r == BookingRefusal.TryAgain);
        (await CountAsync<AppointmentHold>(clinic) + await CountAsync<Appointment>(clinic)).ShouldBe(1);
    }

    [Fact]
    public async Task A_Pause_Should_Know_Every_Booking_That_Was_Made_Before_It()
    {
        var clinic = await CreateOpenClinicAsync();
        var hour = 9;
        var bookings = AllAtOnceAsync(clinic, 4, () => Bookings.BookByClinicAsync(
            Guid.NewGuid(), Choice(clinic, System.Threading.Interlocked.Increment(ref hour)), isWalkIn: false));

        // As the portal does: the user sees how many appointments there are, and confirms that number
        using var session = ActFor(clinic);
        var result = new ChangeResult(false, Array.Empty<long>());
        while (!result.Saved)
        {
            var confirmed = result.AffectedAppointmentIds.Count;
            result = await InUnitOfWorkAsync(async () =>
            {
                await Resolve<Nabda.Locking.IAppLock>().AcquireAsync(Nabda.Locking.AppLockNames.Doctor(clinic.DoctorId));
                var branch = await (await ContextAsync()).Branches.SingleAsync();
                return await Resolve<BranchManager>().PauseAsync(branch, confirmed);
            });
        }

        (await bookings).ShouldAllBe(r => r == null || r == BookingRefusal.NotAvailable || r == BookingRefusal.TryAgain);
        var ids = await InClinicAsync(clinic, context => context.Appointments.OrderBy(a => a.Id).Select(a => a.Id).ToListAsync());
        result.AffectedAppointmentIds.OrderBy(id => id).ShouldBe(ids);
        await RefusedAsync(BookingRefusal.NotAvailable,
            () => Bookings.BookByClinicAsync(Guid.NewGuid(), Choice(clinic, 10, 45), isWalkIn: false));
    }

    private static SlotChoice Choice(Clinic clinic, int hour, int minute = 0)
    {
        return new SlotChoice(clinic.DoctorId, clinic.BranchId, clinic.ServiceId, clinic.SessionId, Monday,
            At(Monday, hour, minute).StartUtc);
    }

    private Task<HeldSlot> HoldAsync(Clinic clinic, int hour, int minute = 0)
    {
        return Bookings.HoldAsync(Guid.NewGuid(), Choice(clinic, hour, minute), Phone);
    }

    private Task<NotBookableReason?> ReasonAsync(Clinic clinic, SlotChannel channel)
    {
        return InUnitOfWorkAsync(() => Resolve<BookingEligibility>().GetReasonAsync(clinic.DoctorId, channel, Clock.Now));
    }

    private static async Task RefusedAsync(BookingRefusal refusal, Func<Task> booking)
    {
        (await Should.ThrowAsync<BookingRefusedException>(booking)).Refusal.ShouldBe(refusal);
    }

    /// <summary>Null for each success. Any error but a refusal fails the test.</summary>
    private async Task<IReadOnlyList<BookingRefusal?>> AllAtOnceAsync(Clinic clinic, int count, Func<Task> book)
    {
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = Enumerable.Range(0, count).Select(_ => Task.Run(async () =>
        {
            await start.Task;
            using var session = ActFor(clinic);
            try
            {
                await book();
                return (BookingRefusal?)null;
            }
            catch (BookingRefusedException exception)
            {
                return exception.Refusal;
            }
        })).ToList();

        start.SetResult();

        return await Task.WhenAll(attempts).WaitAsync(Deadline);
    }

    /// <summary>A clinic that patients can book: reviewed, published, and with a schedule for years ahead.</summary>
    private async Task<Clinic> CreateOpenClinicAsync(Action<Service, DoctorSettings> change = null)
    {
        var clinic = await CreateClinicAsync();
        await InUnitOfWorkAsync(async () =>
        {
            var context = await ContextAsync();
            (await context.Doctors.SingleAsync(d => d.Id == clinic.DoctorId)).VerificationStatus = VerificationStatus.Approved;
            context.Add(new DoctorApplication { DoctorId = clinic.DoctorId, AgreementVersion = "1" });
            foreach (var type in new[] { DocumentType.PracticeLicense, DocumentType.SyndicateCard })
            {
                var file = new StoredFile
                {
                    Id = Guid.NewGuid(), Category = FileCategory.DoctorDocument, ContentType = "application/pdf", Size = 1,
                    Sha256 = new string('0', StoredFile.Sha256Length), StoragePath = Guid.NewGuid().ToString("N")
                };
                var document = new DoctorDocument
                {
                    DoctorId = clinic.DoctorId, Type = type, FileId = file.Id, ExpiryDate = new DateOnly(2040, 1, 1)
                };
                context.AddRange(file, document);
                context.Entry(document).Property(d => d.Status).CurrentValue = DocumentStatus.Accepted;
            }

            await context.SaveChangesAsync();
        });
        await InClinicAsync(clinic, async context =>
        {
            var branch = await context.Branches.SingleAsync();
            (branch.IsActive, branch.IsPublished) = (true, true);
            (await context.ScheduleSessions.SingleAsync()).OnlineBookingEnabled = true;
            var service = await context.Services.SingleAsync();
            var settings = new DoctorSettings { TenantId = clinic.TenantId, MaxDaysAhead = 5000 };
            change?.Invoke(service, settings);
            context.AddRange(settings, new ServiceBranch
            {
                TenantId = clinic.TenantId, OwnerDoctorId = clinic.DoctorId, ServiceId = service.Id, BranchId = branch.Id
            });
            return true;
        });

        return clinic;
    }
}

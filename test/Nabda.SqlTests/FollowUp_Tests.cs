using Abp.Domain.Entities;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Bookings;
using Nabda.Branches;
using Nabda.FollowUps;
using Nabda.Medical;
using Nabda.Payments;
using Nabda.Queue;
using Nabda.Scheduling;
using Nabda.Services;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

/// <summary>What a completed visit gives, and who can use it until when.</summary>
public class FollowUp_Tests : OpenClinicSqlTestBase, IDisposable
{
    private static readonly DateOnly LastDay = Monday.AddDays(14);

    private readonly IClockProvider _originalClock = Clock.Provider;

    private TestClock Time { get; } = new();

    public FollowUp_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
        Clock.Provider = Time;
    }

    public void Dispose()
    {
        Clock.Provider = _originalClock;
    }

    [Fact]
    public async Task A_Visit_Gives_Its_Terms_Once_And_Later_Changes_Do_Not_Touch_Them()
    {
        var clinic = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        await SetPolicyAsync(clinic, p => p);
        var (visit, entry) = await CompleteAsync(clinic, 10);
        await Resolve<QueueManager>().FinishAsync(clinic.DoctorId, entry);
        (await CountAsync<FollowUpEntitlement>(clinic)).ShouldBe(1);

        await SetPolicyAsync(clinic, p => p with { MaxCount = 5, Price = 90, ValidityDays = 1, DurationMinutes = 60 });
        var status = await FindAsync(visit);
        (status.Remaining, status.Terms.Entitlement.Price, status.Terms.ValidUntil).ShouldBe((1, 20m, LastDay));

        var id = await BookAsync(clinic, visit, Monday.AddDays(7), 10);
        var booked = await AppointmentAsync(clinic, id);
        (booked.Type, booked.OriginalAppointmentId, booked.Price, booked.DurationMinutes, booked.Status)
            .ShouldBe((AppointmentType.FollowUp, visit, 20m, 15, AppointmentStatus.Confirmed));
        booked.TenantPatientId.ShouldBe((await AppointmentAsync(clinic, visit)).TenantPatientId);

        // Moving keeps its length, and a finished follow-up gives nothing itself
        await Bookings.RescheduleByClinicAsync(
            Guid.NewGuid(), id, clinic.BranchId, clinic.SessionId, LastDay, At(LastDay, 11).StartUtc);
        (await AppointmentAsync(clinic, id)).DurationMinutes.ShouldBe(15);
        SetTime(LastDay, 10, 50);
        await FinishAsync(clinic, id);
        (await CountAsync<FollowUpEntitlement>(clinic)).ShouldBe(1);
        (await FindAsync(id)).ShouldBeNull();
    }

    [Fact]
    public async Task A_Service_Without_Follow_Ups_Gives_None()
    {
        var clinic = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        await SetPolicyAsync(clinic, p => p with { IsEnabled = false });
        var (visit, _) = await CompleteAsync(clinic, 10);

        (await FindAsync(visit)).ShouldBeNull();
        await Should.ThrowAsync<EntityNotFoundException>(() => BookAsync(clinic, visit, LastDay, 10));
    }

    [Fact]
    public async Task The_Last_Day_Counts_And_The_Day_After_Does_Not()
    {
        var clinic = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        await SetPolicyAsync(clinic, p => p with { MaxCount = 3 });
        var (visit, _) = await CompleteAsync(clinic, 10);

        await RefusedAsync(BookingRefusal.NotAvailable, () => BookAsync(clinic, visit, LastDay.AddDays(7), 10));
        var id = await BookAsync(clinic, visit, LastDay, 10);
        // The doctor is away until the period ends: only the clinic can move it past the end
        await RefusedAsync(BookingRefusal.NotAvailable, () => Bookings.RescheduleByPatientAsync(
            Guid.NewGuid(), id, clinic.SessionId, LastDay.AddDays(7), At(LastDay.AddDays(7), 10).StartUtc));
        await Bookings.RescheduleByClinicAsync(Guid.NewGuid(), id, clinic.BranchId, clinic.SessionId,
            LastDay.AddDays(7), At(LastDay.AddDays(7), 10).StartUtc);

        SetTime(LastDay.AddDays(1), 0, 1);
        await RefusedAsync(BookingRefusal.NotAvailable, () => BookAsync(clinic, visit, LastDay.AddDays(7), 11));
    }

    [Fact]
    public async Task The_Advised_Day_Must_Be_In_The_Period_And_Does_Not_Extend_It()
    {
        var clinic = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        await SetPolicyAsync(clinic, p => p);
        var id = (await ByNumberAsync(clinic, await BookByClinicAsync(Choice(clinic, 10)))).Id;
        SetTime(Monday, 10, 0);
        var queue = Resolve<QueueManager>();
        var entry = await queue.CheckInAsync(clinic.DoctorId, id);
        await queue.StartAsync(clinic.DoctorId, entry);

        await Should.ThrowAsync<UserFriendlyException>(() => AdviseAsync(id, 0, LastDay.AddDays(1)));
        await AdviseAsync(id, 0, LastDay);

        // What was advised can be saved again after the doctor makes the period shorter, but nothing later
        await SetPolicyAsync(clinic, p => p with { ValidityDays = 7 });
        await AdviseAsync(id, 1, LastDay);
        await queue.FinishAsync(clinic.DoctorId, entry);
        await Should.ThrowAsync<UserFriendlyException>(() => AdviseAsync(id, 2, LastDay.AddDays(1)));
        var terms = (await FindAsync(id)).Terms;
        (terms.ValidUntil, terms.RecommendedOn).ShouldBe((Monday.AddDays(7), LastDay));

        // Without follow-ups the period limits nothing
        await SetPolicyAsync(clinic, p => p with { IsEnabled = false });
        var (visit, _) = await CompleteAsync(clinic, 11);
        await AdviseAsync(visit, 0, LastDay.AddDays(90));
    }

    [Fact]
    public async Task During_A_Follow_Up_The_Same_Period_Counts_While_One_Is_Left()
    {
        var clinic = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        await SetPolicyAsync(clinic, p => p with { MaxCount = 2 });
        var (visit, _) = await CompleteAsync(clinic, 10);
        var first = await BookAsync(clinic, visit, Monday.AddDays(7), 10);
        SetTime(Monday.AddDays(7), 10, 0);
        await FinishAsync(clinic, first);
        await Should.ThrowAsync<UserFriendlyException>(() => AdviseAsync(first, 0, LastDay.AddDays(1)));
        await AdviseAsync(first, 0, LastDay);

        var last = await BookAsync(clinic, visit, LastDay, 10);
        SetTime(LastDay, 10, 0);
        await FinishAsync(clinic, last);
        await AdviseAsync(last, 0, LastDay.AddDays(60));
    }

    [Fact]
    public async Task Deleting_Its_Only_Branch_Stops_The_Policy_Until_It_Is_Saved_Again()
    {
        var clinic = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        await SetPolicyAsync(clinic, p => p with { BranchIds = new[] { clinic.BranchId } });
        await InUnitOfWorkAsync(async () => await Resolve<BranchManager>().DeleteAsync(
            await (await ContextAsync()).Branches.SingleAsync(b => b.Id == clinic.BranchId)));

        var policy = (await InUnitOfWorkAsync(() => Resolve<FollowUpManager>().FindPolicyAsync(clinic.ServiceId))).Value;
        (policy.Policy.IsEnabled, policy.BranchIds.Count).ShouldBe((false, 0));
        await SetPolicyAsync(clinic, p => p);
    }

    [Fact]
    public async Task Requests_At_Once_Should_Take_The_Last_One_Once_And_A_Cancelled_One_Can_Be_Booked_Again()
    {
        var clinic = await CreateOpenClinicAsync();
        long visit;
        using (ActFor(clinic))
        {
            await SetPolicyAsync(clinic, p => p);
            (visit, _) = await CompleteAsync(clinic, 10);
        }

        // Other times on two days, so that only the count can stop them
        var turn = -1;
        var results = await AllAtOnceAsync(clinic, 8, () =>
        {
            var i = System.Threading.Interlocked.Increment(ref turn);
            return BookAsync(clinic, visit, Monday.AddDays(i % 2 == 0 ? 7 : 14), 10 + i / 2);
        });
        results.Count(r => r == null).ShouldBe(1);

        using var session = ActFor(clinic);
        var id = await InClinicAsync(clinic, c => c.Appointments.Where(a => a.OriginalAppointmentId == visit).Select(a => a.Id).SingleAsync());
        await Bookings.CancelByClinicAsync(id, true, "Asked");
        id = await BookAsync(clinic, visit, LastDay, 13);

        // Not coming uses it up
        await InClinicAsync(clinic, async c => (await c.Appointments.SingleAsync(a => a.Id == id)).Status = AppointmentStatus.NoShow);
        await RefusedAsync(BookingRefusal.NotAvailable, () => BookAsync(clinic, visit, LastDay, 11));
    }

    [Fact]
    public async Task The_Patient_Books_Online_Only_As_The_Doctor_Allows()
    {
        var clinic = await CreateOpenClinicAsync((_, settings) => settings.AutoConfirm = true);
        using var session = ActFor(clinic);
        await SetPolicyAsync(clinic, p => p with { MaxCount = 9, OnlineBookingEnabled = false });
        var (visit, _) = await CompleteAsync(clinic, 10);
        await RefusedAsync(BookingRefusal.NotAvailable, () => OnlineAsync(clinic, visit, Monday.AddDays(7), 10));

        await SetPolicyAsync(clinic, p => p);
        var key = Guid.NewGuid();
        var number = await OnlineAsync(clinic, visit, Monday.AddDays(7), 10, key);
        (await OnlineAsync(clinic, visit, Monday.AddDays(7), 10, key)).ShouldBe(number); // Pressed twice
        var booked = await ByNumberAsync(clinic, number);
        (booked.Status, booked.Source, booked.DepositDue).ShouldBe((AppointmentStatus.Confirmed, AppointmentSource.Online, 0m));
        // The limits of a phone count as for other online bookings
        await RefusedAsync(BookingRefusal.TooManyBookings, () => OnlineAsync(clinic, visit, Monday.AddDays(7), 11));
        await Bookings.CancelByPatientAsync(booked.Id);

        await SetPolicyAsync(clinic, p => p with { NeedsApproval = true });
        (await ByNumberAsync(clinic, await OnlineAsync(clinic, visit, Monday.AddDays(7), 11))).Status
            .ShouldBe(AppointmentStatus.Pending);
    }

    [Fact]
    public async Task A_Follow_Up_With_A_Deposit_Waits_For_It()
    {
        var clinic = await CreateOpenClinicAsync((_, settings) => settings.AutoConfirm = true);
        using var session = ActFor(clinic);
        await InClinicAsync(clinic, c =>
        {
            c.Add(new ClinicPaymentAccount
            {
                TenantId = clinic.TenantId, Method = ClinicPaymentMethod.InstaPay,
                AccountNumber = "nabda@instapay", AccountName = "Clinic", IsActive = true
            });
            return Task.FromResult(true);
        });
        await SetPolicyAsync(clinic, p => p with { PaymentPolicy = PaymentPolicy.Deposit, DepositAmount = 5 });
        var (visit, _) = await CompleteAsync(clinic, 10);

        var booked = await ByNumberAsync(clinic, await OnlineAsync(clinic, visit, Monday.AddDays(7), 10));

        (booked.Status, booked.DepositDue, booked.ConfirmWhenPaid).ShouldBe((AppointmentStatus.Pending, 5m, true));
        (await InUnitOfWorkAsync(() => Resolve<AppointmentPaymentManager>().CanSendReceiptAsync(booked))).ShouldBeTrue();
    }

    [Fact]
    public async Task Another_Clinic_Should_Not_Reach_A_Follow_Up()
    {
        var clinic = await CreateOpenClinicAsync();
        var other = await CreateOpenClinicAsync();
        long visit;
        using (ActFor(clinic))
        {
            await SetPolicyAsync(clinic, p => p);
            (visit, _) = await CompleteAsync(clinic, 10);
        }

        using var session = ActFor(other);
        (await FindAsync(visit)).ShouldBeNull();
        await Should.ThrowAsync<EntityNotFoundException>(() => BookAsync(other, visit, LastDay, 10));
    }

    [Theory]
    [InlineData(1, 12, 0)] // The visit was yesterday, and there is time
    [InlineData(10, 12, 0)]
    [InlineData(11, 8, 0)] // Too early in the morning
    [InlineData(11, 12, 1)] // Three days before the last one
    [InlineData(13, 12, 1)]
    [InlineData(14, 12, 0)] // The last day is too late to say it
    public async Task Who_Has_Not_Booked_Should_Be_Reminded_Near_The_End(int day, int hour, int expected)
    {
        var clinic = await CreateOpenClinicAsync();
        long visit;
        using (ActFor(clinic))
        {
            await SetPolicyAsync(clinic, p => p);
            (visit, _) = await CompleteAsync(clinic, 10);
        }

        SetTime(Monday.AddDays(day), hour, 0);
        await RemindAsync();

        (await RemindersAsync(clinic, visit)).ShouldBe(expected);
    }

    [Fact]
    public async Task The_Reminder_Should_Come_Once_Before_The_Advised_Day_And_Not_After_Booking()
    {
        var clinic = await CreateOpenClinicAsync();
        long early, booked, cancelled;
        using (ActFor(clinic))
        {
            await SetPolicyAsync(clinic, p => p);
            (early, _) = await CompleteAsync(clinic, 10);
            await AdviseAsync(early, 0, Monday.AddDays(5));
            (booked, _) = await CompleteAsync(clinic, 11);
            (cancelled, _) = await CompleteAsync(clinic, 12);
            await BookAsync(clinic, booked, LastDay, 10);
            await Bookings.CancelByPatientAsync(await BookAsync(clinic, cancelled, LastDay, 11));
        }

        SetTime(Monday.AddDays(2), 12, 0);
        await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Task.Run(RemindAsync)));
        await RemindAsync();
        (await RemindersAsync(clinic, early)).ShouldBe(1);
        (await RemindersAsync(clinic, cancelled)).ShouldBe(0);

        SetTime(Monday.AddDays(12), 12, 0);
        await RemindAsync();
        (await RemindersAsync(clinic, early)).ShouldBe(1);
        (await RemindersAsync(clinic, booked)).ShouldBe(0);
        (await RemindersAsync(clinic, cancelled)).ShouldBe(1);
    }

    [Fact]
    public async Task Nobody_Should_Be_Reminded_Of_What_The_Site_Does_Not_Offer()
    {
        var clinic = await CreateOpenClinicAsync();
        long byPhone, visit;
        using (ActFor(clinic))
        {
            await SetPolicyAsync(clinic, p => p);
            (byPhone, _) = await CompleteAsync(clinic, 10);
            (visit, _) = await CompleteAsync(clinic, 11);
            await SetPolicyAsync(clinic, p => p with { OnlineBookingEnabled = false });
        }

        SetTime(Monday.AddDays(12), 12, 0);
        await RemindAsync();
        (await RemindersAsync(clinic, byPhone)).ShouldBe(0);

        using (ActFor(clinic))
        {
            await SetPolicyAsync(clinic, p => p);
        }

        await SetPublishedAsync(false);
        await RemindAsync();
        (await RemindersAsync(clinic, visit)).ShouldBe(0);

        // Possible again, and one message is left of the plan: only one of the two is told
        await SetPublishedAsync(true);
        await InClinicAsync(clinic, context =>
        {
            context.AddRange(Enumerable.Range(0, Nabda.Features.NabdaFeatureProvider.DefaultMaxMonthlyMessages - 1)
                .Select(_ => new Nabda.Notifications.NotificationLog
                {
                    TenantId = clinic.TenantId, Channel = Nabda.Notifications.NotificationChannel.Sms, Provider = "test",
                    MaskedPhone = "x", Status = Nabda.Notifications.NotificationStatus.Sent, CreationTime = Clock.Now,
                    AttemptedAt = Clock.Now, AttemptId = Guid.NewGuid()
                }));
            return Task.FromResult(true);
        });
        await RemindAsync();
        (await RemindersAsync(clinic, byPhone) + await RemindersAsync(clinic, visit)).ShouldBe(1);

        Task SetPublishedAsync(bool isPublished) => InClinicAsync(clinic, async context =>
            (await context.Branches.SingleAsync()).IsPublished = isPublished);
    }

    [Fact]
    public async Task A_Procedure_Should_Have_Online_Follow_Ups_But_Never_For_The_Doctor()
    {
        var clinic = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        await InClinicAsync(clinic, async context =>
        {
            var service = await context.Services.SingleAsync();
            service.Type = ServiceType.Procedure;
            await Resolve<ProcedureRules>().SetAsync(
                service, new ProcedureDetails(null, null, null, null, false, null, null, null));
            return true;
        });
        await SetPolicyAsync(clinic, p => p with { MaxCount = 2 });
        var (visit, _) = await CompleteAsync(clinic, 10);

        await OnlineAsync(clinic, visit, Monday.AddDays(7), 10);

        var phone = await InClinicAsync(clinic, async context => await (
            from appointment in context.Appointments
            join patient in context.TenantPatients on appointment.TenantPatientId equals patient.Id
            join person in context.Patients.IgnoreQueryFilters() on patient.PatientId equals person.Id
            where appointment.Id == visit
            select person.Phone).SingleAsync());
        await SetDoctorPhoneAsync(clinic, phone);
        await Should.ThrowAsync<UserFriendlyException>(() => OnlineAsync(clinic, visit, Monday.AddDays(7), 11));
        await Should.ThrowAsync<UserFriendlyException>(() => BookAsync(clinic, visit, Monday.AddDays(7), 11));
    }

    private Task RemindAsync() => Resolve<FollowUpReminders>().RunAsync();

    private Task<int> RemindersAsync(Clinic clinic, long visit)
    {
        var payload = JsonSerializer.Serialize(new PatientNotification.Payload(visit, PatientMessage.FollowUpReminder));

        return InClinicAsync(clinic, c => c.OutboxMessages.CountAsync(m => m.PayloadJson == payload));
    }

    private Task SetPolicyAsync(Clinic clinic, Func<FollowUpPolicyDetails, FollowUpPolicyDetails> change)
    {
        return InUnitOfWorkAsync(async () => await Resolve<FollowUpManager>().SetPolicyAsync(
            await (await ContextAsync()).Services.SingleAsync(s => s.Id == clinic.ServiceId),
            change(new FollowUpPolicyDetails(true, 1, 14, 20, 15, PaymentPolicy.AtClinic, null, false, true, Array.Empty<int>()))));
    }

    private Task AdviseAsync(long visit, int seen, DateOnly day)
    {
        return Resolve<MedicalVisitManager>().SaveAsync(
            visit, seen, new MedicalVisitText(null, "Cold", null, null, Array.Empty<Medicine>(), null, day));
    }

    /// <summary>A visit on Monday, which is over.</summary>
    private async Task<(long Id, long EntryId)> CompleteAsync(Clinic clinic, int hour)
    {
        var id = (await ByNumberAsync(clinic, await BookByClinicAsync(Choice(clinic, hour)))).Id;
        SetTime(Monday, hour, 0);

        return (id, await FinishAsync(clinic, id));
    }

    private async Task<long> FinishAsync(Clinic clinic, long id)
    {
        var queue = Resolve<QueueManager>();
        var entry = await queue.CheckInAsync(clinic.DoctorId, id);
        await queue.StartAsync(clinic.DoctorId, entry);
        await queue.FinishAsync(clinic.DoctorId, entry);

        return entry;
    }

    private void SetTime(DateOnly day, int hour, int minute)
    {
        Time.Offset = At(day, hour, minute).StartUtc.Value.AddSeconds(1) - DateTime.UtcNow;
    }

    private static SlotChoice Choice(Clinic clinic, long visit, DateOnly day, int hour)
    {
        return new SlotChoice(
            clinic.DoctorId, clinic.BranchId, clinic.ServiceId, clinic.SessionId, day, At(day, hour).StartUtc, visit);
    }

    private async Task<long> BookAsync(Clinic clinic, long visit, DateOnly day, int hour)
    {
        var number = await Bookings.BookFollowUpByClinicAsync(Guid.NewGuid(), Choice(clinic, visit, day, hour), false);

        return (await ByNumberAsync(clinic, number)).Id;
    }

    private Task<string> OnlineAsync(Clinic clinic, long visit, DateOnly day, int hour, Guid? key = null)
    {
        return Bookings.BookFollowUpByPatientAsync(key ?? Guid.NewGuid(), Choice(clinic, visit, day, hour), "en");
    }

    private Task<FollowUpStatus> FindAsync(long visit)
    {
        return InUnitOfWorkAsync(() => Resolve<FollowUpManager>().FindAsync(visit));
    }

    private Task<Appointment> AppointmentAsync(Clinic clinic, long id)
    {
        return InClinicAsync(clinic, context => context.Appointments.AsNoTracking().SingleAsync(a => a.Id == id));
    }

    private Task<Appointment> ByNumberAsync(Clinic clinic, string number)
    {
        return InClinicAsync(clinic, context => context.Appointments.AsNoTracking().SingleAsync(a => a.Number == number));
    }
}

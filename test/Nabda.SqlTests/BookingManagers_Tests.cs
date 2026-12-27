using Abp.Domain.Entities;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Login;
using Nabda.Bookings;
using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

/// <summary>Nothing takes a time past the managers' checks.</summary>
public class BookingManagers_Tests : BookingSqlTestBase
{
    public BookingManagers_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
    }

    [Fact]
    public async Task A_New_Row_Should_Get_The_Clinic_Of_The_Context_And_Refuse_Another_Doctors_Setup()
    {
        var mine = await CreateClinicAsync();
        var theirs = await CreateClinicAsync();
        var wish = At(Monday, 10);

        foreach (var change in new Action<BookedSlot>[]
                 {
                     r => r.BranchId = theirs.BranchId,
                     r => r.ServiceId = theirs.ServiceId,
                     r => r.ScheduleSessionId = theirs.SessionId
                 })
        {
            var appointment = NewAppointment(mine, wish);
            change(appointment);
            await Should.ThrowAsync<EntityNotFoundException>(() => BookAsync(mine, wish, context =>
                Resolve<AppointmentManager>().CreateAsync(context, appointment, AppointmentActor.Staff)));

            var hold = NewHold(mine, wish);
            change(hold);
            await Should.ThrowAsync<EntityNotFoundException>(() => BookAsync(mine, wish, context =>
                Resolve<AppointmentHoldManager>().CreateAsync(context, hold)));
        }

        // Whatever the caller wrote, the clinic and doctor are those of the transaction
        var wrong = NewAppointment(mine, wish);
        wrong.TenantId = theirs.TenantId;
        wrong.DoctorId = theirs.DoctorId;
        await BookAsync(mine, wish, context =>
            Resolve<AppointmentManager>().CreateAsync(context, wrong, AppointmentActor.Staff));

        var saved = await InClinicAsync(mine, c => c.Appointments.SingleAsync());
        (saved.TenantId, saved.DoctorId).ShouldBe((mine.TenantId, mine.DoctorId));
        (await CountAsync<AppointmentHold>(mine)).ShouldBe(0);
    }

    [Fact]
    public async Task Saving_Should_Need_The_Locked_Dates_Of_The_Row_And_A_Context_That_Is_Still_Open()
    {
        var clinic = await CreateClinicAsync();
        var nextDay = At(Tuesday, 10);
        BookingContext kept = null;

        var exception = await Should.ThrowAsync<BookingRefusedException>(() => BookAsync(clinic, At(Monday, 10), context =>
            Resolve<AppointmentManager>().CreateAsync(context, NewAppointment(clinic, nextDay), AppointmentActor.Staff)));
        exception.Refusal.ShouldBe(BookingRefusal.TryAgain);

        await BookAsync(clinic, nextDay, context =>
        {
            kept = context;
            return Task.CompletedTask;
        });
        await Should.ThrowAsync<InvalidOperationException>(() => InClinicAsync(clinic, async _ =>
        {
            await Resolve<AppointmentHoldManager>().CreateAsync(kept, NewHold(clinic, nextDay));
            return true;
        }));

        (await CountAsync<Appointment>(clinic)).ShouldBe(0);
        (await CountAsync<AppointmentHold>(clinic)).ShouldBe(0);
    }

    [Fact]
    public async Task A_Hold_Should_Be_Created_Extended_Once_And_Become_An_Appointment_Of_Its_Time()
    {
        var clinic = await CreateClinicAsync();
        var other = await CreateClinicAsync();
        var wish = At(Monday, 10);
        var hold = NewHold(clinic, wish);
        hold.Price = 80;
        var holds = Resolve<AppointmentHoldManager>();

        await BookAsync(clinic, wish, context => holds.CreateAsync(context, hold));
        hold.TokenHash.ShouldBe(SecretToken.Hash(Resolve<HoldTokens>().Create(hold.PublicId)));

        await Should.ThrowAsync<EntityNotFoundException>(() => BookAsync(other, wish,
            context => holds.TryExtendForReceiptAsync(context, hold.Id)));
        await BookAsync(clinic, wish, async context =>
        {
            (await holds.TryExtendForReceiptAsync(context, hold.Id)).ShouldBeTrue();
        });
        await BookAsync(clinic, wish, async context =>
        {
            (await holds.TryExtendForReceiptAsync(context, hold.Id)).ShouldBeFalse();
        });

        // What the caller says about the time and price is replaced by what was held
        var details = NewAppointment(clinic, At(Monday, 12));
        await BookAsync(clinic, wish, async context =>
        {
            (await holds.TryConvertAsync(context, hold.Id, details, AppointmentActor.Patient)).ShouldBeTrue();
        });
        await BookAsync(clinic, wish, async context =>
        {
            (await holds.TryConvertAsync(context, hold.Id, NewAppointment(clinic, wish), AppointmentActor.Patient))
                .ShouldBeFalse();
        });

        var appointment = await InClinicAsync(clinic, c => c.Appointments.SingleAsync());
        (appointment.StartUtc, appointment.Price).ShouldBe((wish.StartUtc, 80));
        var stored = await InClinicAsync(clinic, c => c.AppointmentHolds.SingleAsync());
        stored.AppointmentId.ShouldBe(appointment.Id);
        stored.ExtendedAt.ShouldNotBeNull();
    }

    [Fact]
    public async Task An_Expired_Hold_Should_Not_Become_An_Appointment()
    {
        var clinic = await CreateClinicAsync();
        var wish = At(Monday, 10);
        var id = await InClinicAsync(clinic, async context =>
        {
            var hold = NewHold(clinic, wish);
            hold.PublicId = Guid.NewGuid();
            hold.TokenHash = "x";
            hold.ExpiresAt = Abp.Timing.Clock.Now.AddSeconds(-1);
            context.Add(hold);
            await context.SaveChangesAsync();
            return hold.Id;
        });

        await BookAsync(clinic, wish, async context =>
        {
            (await Resolve<AppointmentHoldManager>()
                .TryConvertAsync(context, id, NewAppointment(clinic, wish), AppointmentActor.Patient)).ShouldBeFalse();
        });
        (await CountAsync<Appointment>(clinic)).ShouldBe(0);
    }

    [Fact]
    public async Task A_Rescheduling_Should_Be_Confirmed_Only_Inside_The_Booking_Lock()
    {
        var clinic = await CreateClinicAsync();
        var wish = At(Monday, 10);
        await AddRowAsync(clinic, wish, a => a.Status = AppointmentStatus.ReschedulingPending);
        var id = await InClinicAsync(clinic, c => c.Appointments.Select(a => a.Id).SingleAsync());
        var manager = Resolve<AppointmentManager>();

        await Should.ThrowAsync<UserFriendlyException>(() => InClinicAsync(clinic, async context =>
        {
            await manager.ChangeStatusAsync(
                await context.Appointments.SingleAsync(), AppointmentStatus.Confirmed, AppointmentActor.Staff);
            return true;
        }));

        // Not the appointment's date
        (await Should.ThrowAsync<BookingRefusedException>(() => BookAsync(clinic, At(Tuesday, 10),
                context => manager.ConfirmRescheduledAsync(context, id, AppointmentActor.Staff))))
            .Refusal.ShouldBe(BookingRefusal.TryAgain);

        await BookAsync(clinic, wish, context => manager.ConfirmRescheduledAsync(context, id, AppointmentActor.Staff));
        await Should.ThrowAsync<UserFriendlyException>(() => BookAsync(clinic, wish,
            context => manager.ConfirmRescheduledAsync(context, id, AppointmentActor.Staff)));

        (await InClinicAsync(clinic, c => c.Appointments.Select(a => a.Status).SingleAsync()))
            .ShouldBe(AppointmentStatus.Confirmed);
        (await CountAsync<AppointmentStatusHistory>(clinic)).ShouldBe(1);
    }

    private async Task BookAsync(Clinic clinic, Wish lockFor, Func<BookingContext, Task> work)
    {
        using var session = ActFor(clinic);
        await Transaction().RunAsync(clinic.DoctorId, lockFor.Dates, async context =>
        {
            await work(context);
            return true;
        });
    }
}

using Abp;
using Abp.Authorization.Users;
using Abp.Domain.Uow;
using Abp.Notifications;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Authorization.Users;
using Nabda.Bookings;
using Nabda.Notifications;
using Nabda.Otp;
using Nabda.Outbox;
using Nabda.Patients;
using Nabda.Payments;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

/// <summary>Who is told what in the portal and in the account of a patient.</summary>
public class Notices_Tests : OpenClinicSqlTestBase
{
    public Notices_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
    }

    private UserNotices Notices => Resolve<UserNotices>();

    [Fact]
    public async Task A_Booking_Should_Be_Told_Once_To_Those_Who_May_See_It()
    {
        var clinic = await CreateOpenClinicAsync();
        var other = await CreateOpenClinicAsync();
        const string View = PermissionNames.Clinic_Appointments_View;
        var allowed = new List<UserIdentifier>();
        // More than ABP sends at once
        for (var i = 0; i < 6; i++)
        {
            allowed.Add(await CreateStaffAsync(clinic, true, View));
        }

        var unable = await CreateStaffAsync(clinic, true, PermissionNames.Clinic_Queue);
        var inactive = await CreateStaffAsync(clinic, false, View);
        var stranger = await CreateStaffAsync(other, true, View);
        string number;
        using (ActFor(clinic))
        {
            number = await ConfirmAsync(await HoldAsync(clinic, 10));
        }

        var message = (await MessagesAsync(clinic, StaffNotice.Type)).ShouldHaveSingleItem();
        await ParallelAsync(3, async _ =>
        {
            try
            {
                await HandleAsync<StaffNotice>(message);
            }
            catch (DbUpdateException)
            {
                // Written by another one. The outbox tries again.
            }

            return true;
        });
        await HandleAsync<StaffNotice>(message);

        foreach (var user in allowed)
        {
            var (total, items) = await Notices.GetAsync(user, false, 0, 10);
            total.ShouldBe(1);
            var notice = items.Single();
            (notice.Kind, notice.Data.Number, notice.IsRead).ShouldBe((Nabda.Notifications.Notices.NewBooking, number, false));
            notice.Data.Doctor.ShouldBeNull();
        }

        foreach (var user in new[] { unable, inactive, stranger })
        {
            (await RowsAsync(user)).ShouldBe(0);
        }

        // Only their own
        var mine = (await Notices.GetAsync(allowed[0], false, 0, 1)).Items.Single();
        await Notices.MarkReadAsync(allowed[1], mine.Id);
        await Notices.MarkReadAsync(stranger, mine.Id);
        (await Notices.CountUnreadAsync(allowed[0], false)).ShouldBe(1);
        await Notices.MarkReadAsync(allowed[0], mine.Id);
        (await Notices.CountUnreadAsync(allowed[0], false)).ShouldBe(0);
        (await Notices.CountUnreadAsync(allowed[1], false)).ShouldBe(1);
        await Notices.MarkReadAsync(allowed[1], null);
        (await Notices.CountUnreadAsync(allowed[1], false)).ShouldBe(0);

        // What was sent before is hidden with the permission
        await InUnitOfWorkAsync(async () =>
        {
            using var tenant = Resolve<IUnitOfWorkManager>().Current.SetTenantId(clinic.TenantId);
            await Resolve<UserManager>().ProhibitPermissionAsync(
                await Resolve<UserManager>().GetUserByIdAsync(allowed[2].UserId),
                Resolve<Abp.Authorization.IPermissionManager>().GetPermission(View));
        });
        (await Notices.CountUnreadAsync(allowed[2], false)).ShouldBe(0);
        (await Notices.GetAsync(allowed[2], false, 0, 10)).Total.ShouldBe(0);
    }

    [Fact]
    public async Task A_Failed_Booking_And_What_The_Staff_Do_Should_Tell_Nobody()
    {
        var clinic = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        var hold = await HoldAsync(clinic, 10);
        await Should.ThrowAsync<Exception>(() => ConfirmAsync(hold, token: "wrong"));
        await BookByClinicAsync(Choice(clinic, 12));

        (await MessagesAsync(clinic, StaffNotice.Type)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_Cancellation_That_Owes_Money_Should_Say_So_To_Those_Who_Return_It()
    {
        var clinic = await CreateOpenClinicAsync();
        var cashier = await CreateStaffAsync(clinic, true, PermissionNames.Clinic_Appointments_View,
            PermissionNames.Clinic_Payments_View, PermissionNames.Clinic_Payments_Refund);
        var receptionist = await CreateStaffAsync(clinic, true, PermissionNames.Clinic_Appointments_View);
        using var session = ActFor(clinic);
        var id = await IdAsync(clinic, await ConfirmAsync(await HoldAsync(clinic, 10)));
        await Resolve<AppointmentPaymentManager>().RecordAsync(
            Guid.NewGuid(), id, new PaidMoney(ClinicPaymentMethod.Cash, 1, null));
        await Bookings.CancelByPatientAsync(id);

        await HandleAsync<StaffNotice>((await MessagesAsync(clinic, StaffNotice.Type)).Last());

        (await KindAsync(cashier)).ShouldBe("RefundAsked");
        (await KindAsync(receptionist)).ShouldBe(Nabda.Notifications.Notices.CancelledByPatient);

        async Task<string> KindAsync(UserIdentifier user)
        {
            return (await Notices.GetAsync(user, false, 0, 10)).Items.Single().Kind;
        }
    }

    [Fact]
    public async Task A_Patient_Should_Read_In_The_Account_What_Did_Not_Reach_The_Phone()
    {
        var clinic = await CreateOpenClinicAsync();
        var phone = NewPhone();
        string number;
        using (ActFor(clinic))
        {
            number = await ConfirmAsync(await HoldAsync(clinic, 10, phone: phone));
        }

        var user = await Resolve<PatientAccountManager>().RegisterAsync(
            await ProofAsync(phone, OtpPurpose.PatientPasswordReset), Mona, "Patient-123");
        var patient = new UserIdentifier(null, user.Id);
        var message = (await MessagesAsync(clinic, PatientNotification.Type)).Last();
        FailFor(phone);
        await Should.ThrowAsync<Exception>(() => HandleAsync<PatientNotification>(message));
        await Should.ThrowAsync<Exception>(() => HandleAsync<PatientNotification>(message));

        var notice = (await Notices.GetAsync(patient, true, 0, 10)).Items.ShouldHaveSingleItem();
        (notice.Kind, notice.Data.Number).ShouldBe(("Patient.Received", number));
        (await RowsAsync(patient)).ShouldBe(1);
    }

    [Theory]
    [InlineData(PatientMessage.PaymentAccepted)]
    [InlineData(PatientMessage.Refunded)]
    public async Task A_Receipt_For_Money_Should_Cost_A_Message_Only_Without_An_Account(PatientMessage kind)
    {
        var clinic = await CreateOpenClinicAsync();
        var (guest, member) = (NewPhone(), NewPhone());
        long guestId, memberId;
        using (ActFor(clinic))
        {
            guestId = await IdAsync(clinic, await BookByClinicAsync(Choice(clinic, 10), phone: guest));
            memberId = await IdAsync(clinic, await BookByClinicAsync(Choice(clinic, 12), phone: member));
        }

        var user = await Resolve<PatientAccountManager>().RegisterAsync(
            await ProofAsync(member, OtpPurpose.PatientPasswordReset), Mona, "Patient-123");
        foreach (var id in new[] { guestId, memberId })
        {
            await HandleAsync<PatientNotification>(new OutboxMessage
            {
                Id = Random.Shared.NextInt64(1L << 40, 1L << 50), TenantId = clinic.TenantId,
                PayloadJson = System.Text.Json.JsonSerializer.Serialize(new PatientNotification.Payload(id, kind))
            });
        }

        SentTo(guest).ShouldBe(1);
        SentTo(member).ShouldBe(0);
        (await Notices.GetAsync(new UserIdentifier(null, user.Id), true, 0, 10)).Items.Single().Kind.ShouldBe("Patient." + kind);
    }

    private int SentTo(string phone)
    {
        return Resolve<SmsScript>().Sent.Concat(Resolve<WhatsAppScript>().Sent).Count(m => m.Recipient == phone);
    }

    /// <summary>Only for this phone, because other tests send at the same time.</summary>
    private void FailFor(string phone)
    {
        foreach (var script in new[] { Resolve<SmsScript>(), Resolve<WhatsAppScript>() })
        {
            script.OnSend = (message, _) => message.Recipient == phone
                ? throw new InvalidOperationException("No signal")
                : Task.CompletedTask;
        }
    }

    private Task<long> IdAsync(Clinic clinic, string number)
    {
        return InClinicAsync(clinic, c => c.Appointments.Where(a => a.Number == number).Select(a => a.Id).SingleAsync());
    }

    private Task<List<OutboxMessage>> MessagesAsync(Clinic clinic, string type)
    {
        return InClinicAsync(clinic, c => c.OutboxMessages.AsNoTracking()
            .Where(m => m.TenantId == clinic.TenantId && m.EventType == type).OrderBy(m => m.Id).ToListAsync());
    }

    private Task<int> RowsAsync(UserIdentifier user)
    {
        return InUnitOfWorkAsync(async () => await (await ContextAsync()).Set<UserNotificationInfo>().IgnoreQueryFilters()
            .CountAsync(n => n.TenantId == user.TenantId && n.UserId == user.UserId));
    }

    /// <summary>As the outbox does it: as the clinic, without a transaction around it.</summary>
    private async Task HandleAsync<T>(OutboxMessage message)
        where T : IOutboxHandler
    {
        using var session = Resolve<Abp.Runtime.Session.IAbpSession>().Use(message.TenantId, null);
        using var unitOfWork = Resolve<IUnitOfWorkManager>().Begin(new UnitOfWorkOptions { IsTransactional = false });
        await Resolve<T>().HandleAsync(message.Id, message.PayloadJson, CancellationToken.None);
        await unitOfWork.CompleteAsync();
    }

    private async Task<UserIdentifier> CreateStaffAsync(Clinic clinic, bool isActive, params string[] permissions)
    {
        var name = "s" + Guid.NewGuid().ToString("N");
        var id = await InClinicAsync(clinic, async context =>
        {
            var user = new User
            {
                TenantId = clinic.TenantId, UserType = UserType.Receptionist, UserName = name,
                NormalizedUserName = name.ToUpperInvariant(), Name = "Test", Surname = "Staff", IsActive = isActive,
                EmailAddress = name + "@test.invalid", NormalizedEmailAddress = (name + "@test.invalid").ToUpperInvariant(),
                Password = "not-used"
            };
            context.Add(user);
            await context.SaveChangesAsync();
            context.AddRange(permissions.Select(p => new UserPermissionSetting
            {
                TenantId = clinic.TenantId, UserId = user.Id, Name = p, IsGranted = true
            }));

            return user.Id;
        });

        return new UserIdentifier(clinic.TenantId, id);
    }
}

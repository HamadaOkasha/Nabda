using Abp.Domain.Uow;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Bookings;
using Nabda.Otp;
using Nabda.Patients;
using Nabda.Text;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

/// <summary>What a patient without an account may do, and what stops bookings that nobody comes to.</summary>
public class GuestBooking_Tests : OpenClinicSqlTestBase
{
    public GuestBooking_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
    }

    [Fact]
    public async Task A_Booking_Should_Save_The_Patient_With_Their_Consent_Once_For_Each_Name()
    {
        var clinic = await CreateOpenClinicAsync();
        var other = await CreateOpenClinicAsync();
        var phone = NewPhone();
        using (ActFor(clinic))
        {
            await ConfirmAsync(await HoldAsync(clinic, 10, phone: phone), patient: Mona with { FullName = " أحمد  علي " });
            await Bookings.BookByClinicAsync(Guid.NewGuid(), Choice(clinic, 11), false, phone,
                Mona with { FullName = "احمد على" }, ConsentChannel.Paper);
            await BookByClinicAsync(Choice(clinic, 12), phone: phone);
        }

        using (ActFor(other))
        {
            await ConfirmAsync(await HoldAsync(other, 10, phone: phone), patient: Mona with { FullName = "احمد علي" });
        }

        var (patients, consents) = await InUnitOfWorkAsync(async () =>
        {
            var context = await ContextAsync();
            return (await context.Patients.AsNoTracking().Where(p => p.Phone == phone).OrderBy(p => p.Id).ToListAsync(),
                await context.PatientConsents.AsNoTracking().Where(c => c.Phone == phone).OrderBy(c => c.Id).ToListAsync());
        });
        patients.Select(p => p.FullName).ShouldBe(new[] { "أحمد علي", "Mona Ali" });
        patients[0].PhoneVerifiedAt.ShouldNotBeNull();
        patients[1].PhoneVerifiedAt.ShouldBeNull();
        consents.Select(c => c.Channel).ShouldBe(new[]
        {
            ConsentChannel.Code, ConsentChannel.Paper, ConsentChannel.Paper, ConsentChannel.Code
        });
        consents.ShouldAllBe(c => c.TextVersion == "test-1");
        // The base class made number 1
        (await NumbersAsync(clinic)).ShouldBe(new[] { 1, 2, 3 });
        (await NumbersAsync(other)).ShouldBe(new[] { 1, 2 });
    }

    [Fact]
    public async Task Nothing_Should_Be_Booked_Without_Consent_A_Name_Or_The_Right_Phone()
    {
        var clinic = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        var phone = NewPhone();
        var hold = await HoldAsync(clinic, 10, phone: phone);
        var good = await ProofAsync(phone);

        foreach (var proof in new[]
                 {
                     null, "x", new string('0', 64), await ProofAsync(NewPhone()),
                     await ProofAsync(phone, OtpPurpose.BookingAccess)
                 })
        {
            await RefusedAsync(BookingRefusal.PhoneNotVerified, () => ConfirmAsync(proof, Mona));
        }

        foreach (var patient in new[]
                 {
                     Mona with { ConsentVersion = null }, Mona with { FullName = null }, Mona with { FullName = " 12 ab " },
                     Mona with { FullName = new string('a', 129) }, Mona with { FullName = new string('\uFDFA', 100) }
                 })
        {
            await Should.ThrowAsync<UserFriendlyException>(() => ConfirmAsync(good, patient));
        }

        (await CountAsync<Appointment>(clinic)).ShouldBe(0);
        (await NumbersAsync(clinic)).ShouldBe(new[] { 1 });

        // The refusals did not use it up, and it works once
        await ConfirmAsync(good, Mona);
        await RefusedAsync(BookingRefusal.HoldExpired, () => ConfirmAsync(good, Mona));

        Task<string> ConfirmAsync(string proof, PatientDetails patient) =>
            Bookings.ConfirmHoldAsync(Guid.NewGuid(), hold.PublicId, hold.Token, proof, patient);
    }

    [Fact]
    public async Task A_Phone_Should_Hold_And_Book_A_Few_Times_In_All_Clinics()
    {
        var clinics = new[] { await CreateOpenClinicAsync(), await CreateOpenClinicAsync(), await CreateOpenClinicAsync() };
        var phone = NewPhone();
        for (var i = 0; i < 2; i++)
        {
            using var session = ActFor(clinics[i]);
            var hold = await HoldAsync(clinics[i], 10, phone: phone);
            await HoldAsync(clinics[i], 11, phone: phone);
            await RefusedAsync(BookingRefusal.TooManyHolds, () => HoldAsync(clinics[i], 12, phone: phone));
            await ConfirmAsync(hold);

            // Another on the same day with the same doctor
            var same = await LiveHoldAsync(clinics[i]);
            await RefusedAsync(BookingRefusal.TooManyBookings, () => ConfirmAsync(same));
            await Bookings.ReleaseHoldAsync(same.PublicId, same.Token);
        }

        using var last = ActFor(clinics[2]);
        var third = await HoldAsync(clinics[2], 10, phone: phone);
        await RefusedAsync(BookingRefusal.TooManyBookings, () => ConfirmAsync(third));
        // The reception knows the patient
        await BookByClinicAsync(Choice(clinics[2], 12), phone: phone);

        // One that is cancelled makes room
        using (ActFor(clinics[0]))
        {
            await Bookings.CancelByPatientAsync(await AppointmentIdAsync(clinics[0]));
        }

        await ConfirmAsync(third);
    }

    private async Task<HeldSlot> LiveHoldAsync(Clinic clinic)
    {
        var hold = await InClinicAsync(clinic,
            context => context.AppointmentHolds.AsNoTracking().SingleAsync(h => h.AppointmentId == null));

        return new HeldSlot(hold.PublicId, Resolve<HoldTokens>().Create(hold.PublicId), default, default, null, 0, 0);
    }

    [Fact]
    public async Task Two_Confirmations_Of_One_Phone_At_Once_Should_Make_One_Appointment()
    {
        var clinic = await CreateOpenClinicAsync();
        var phone = NewPhone();
        HeldSlot[] holds;
        using (ActFor(clinic))
        {
            holds = new[] { await HoldAsync(clinic, 10, phone: phone), await HoldAsync(clinic, 11, phone: phone) };
        }

        var turn = -1;
        var results = await AllAtOnceAsync(clinic, 2, () => ConfirmAsync(holds[Interlocked.Increment(ref turn)]));

        results.OrderBy(r => r).ShouldBe(new BookingRefusal?[] { null, BookingRefusal.TooManyBookings });
        (await CountAsync<Appointment>(clinic)).ShouldBe(1);
    }

    [Fact]
    public async Task The_Limits_Of_A_Phone_Should_Hold_For_Two_Clinics_At_Once()
    {
        var clinics = new[] { await CreateOpenClinicAsync(), await CreateOpenClinicAsync(), await CreateOpenClinicAsync() };
        var phone = NewPhone();
        using (ActFor(clinics[2]))
        {
            await HoldAsync(clinics[2], 10, phone: phone);
        }

        // Different clinics have different booking locks: only the lock of the phone is left
        var holds = new HeldSlot[2];
        (await InBothAsync(async i => holds[i] = await HoldAsync(clinics[i], 10, phone: phone)))
            .ShouldBe(new BookingRefusal?[] { null, BookingRefusal.TooManyHolds });

        using (ActFor(clinics[2]))
        {
            await ConfirmAsync(await LiveHoldAsync(clinics[2]));
        }

        for (var i = 0; i < 2; i++)
        {
            using var session = ActFor(clinics[i]);
            holds[i] ??= await HoldAsync(clinics[i], 10, phone: phone);
        }

        (await InBothAsync(i => ConfirmAsync(holds[i])))
            .ShouldBe(new BookingRefusal?[] { null, BookingRefusal.TooManyBookings });

        async Task<IEnumerable<BookingRefusal?>> InBothAsync(Func<int, Task> work)
        {
            var results = await Task.WhenAll(new[] { 0, 1 }.Select(i => AllAtOnceAsync(clinics[i], 1, () => work(i))));
            return results.SelectMany(r => r).OrderBy(r => r);
        }
    }

    [Fact]
    public async Task A_Booking_Of_The_Reception_Should_Move_Whatever_Is_Booked_Online()
    {
        var clinic = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        var phone = NewPhone();
        await BookByClinicAsync(Choice(clinic, 12), phone: phone);
        var id = await AppointmentIdAsync(clinic);
        await ConfirmAsync(await HoldAsync(clinic, 10, phone: phone));

        var time = Choice(clinic, 11);
        await Bookings.RescheduleByPatientAsync(Guid.NewGuid(), id, time.ScheduleSessionId, time.SessionDate, time.StartUtc);
    }

    [Theory]
    [InlineData(3, 1, AppointmentStatus.Pending)]
    [InlineData(2, 1, AppointmentStatus.Confirmed)]
    [InlineData(3, 91, AppointmentStatus.Confirmed)]
    public async Task A_Patient_Who_Did_Not_Come_Should_Wait_For_Approval(int noShows, int daysAgo, AppointmentStatus expected)
    {
        var clinic = await CreateOpenClinicAsync((_, settings) => settings.AutoConfirm = true);
        using var session = ActFor(clinic);
        var phone = NewPhone();
        await BookByClinicAsync(Choice(clinic, 12), phone: phone);
        var patientId = await InClinicAsync(clinic, context => context.Appointments.Select(a => a.TenantPatientId).SingleAsync());
        for (var i = 0; i < noShows; i++)
        {
            await AddRowAsync(clinic, new Wish(Timing.EgyptTime.Today(Abp.Timing.Clock.Now).AddDays(-daysAgo), null), a =>
            {
                a.TenantPatientId = patientId;
                a.Status = AppointmentStatus.NoShow;
            });
        }

        var number = await ConfirmAsync(await HoldAsync(clinic, 10, phone: phone));

        (await InClinicAsync(clinic, context => context.Appointments.SingleAsync(a => a.Number == number))).Status.ShouldBe(expected);
        (await MessagesAsync(clinic)).Last().ShouldBe(
            expected == AppointmentStatus.Pending ? PatientMessage.Received : PatientMessage.Confirmed);
    }

    [Fact]
    public async Task A_Patient_Should_Cancel_Until_The_Deadline()
    {
        var clinic = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        await ConfirmAsync(await HoldAsync(clinic, 10));
        var id = await AppointmentIdAsync(clinic);

        await SetDeadlineAsync(clinic, 1_000_000);
        await RefusedAsync(BookingRefusal.ChangeNotAllowed, () => Bookings.CancelByPatientAsync(id));
        await SetDeadlineAsync(clinic, 48);
        await Bookings.CancelByPatientAsync(id);
        await Bookings.CancelByPatientAsync(id);

        var history = await InClinicAsync(clinic, context => context.AppointmentStatusHistory.AsNoTracking()
            .OrderBy(h => h.Id).Select(h => new { h.ToStatus, h.ActorType }).ToListAsync());
        history.Select(h => h.ToStatus).ShouldBe(new[] { AppointmentStatus.Pending, AppointmentStatus.CancelledByPatient });
        history.ShouldAllBe(h => h.ActorType == AppointmentActor.Patient);
        (await MessagesAsync(clinic)).ShouldBe(new[] { PatientMessage.Received, PatientMessage.CancelledByPatient });
        // The time is free again
        await HoldAsync(clinic, 10);

        foreach (var status in new[] { AppointmentStatus.Completed, AppointmentStatus.NoShow, AppointmentStatus.CancelledByDoctor })
        {
            await InClinicAsync(clinic, async context => (await context.Appointments.SingleAsync()).Status = status);
            await RefusedAsync(BookingRefusal.ChangeNotAllowed, () => Bookings.CancelByPatientAsync(id));
        }
    }

    [Fact]
    public async Task A_Patient_Should_Move_An_Appointment_Once()
    {
        var clinic = await CreateOpenClinicAsync();
        var other = await CreateOpenClinicAsync();
        using var session = ActFor(clinic);
        var number = await ConfirmAsync(await HoldAsync(clinic, 10));
        var id = await AppointmentIdAsync(clinic);
        await HoldAsync(clinic, 12);
        var key = Guid.NewGuid();

        await RefusedAsync(BookingRefusal.ChangeNotAllowed, () => MoveAsync(Choice(clinic, 10)));
        await RefusedAsync(BookingRefusal.SlotTaken, () => MoveAsync(Choice(clinic, 12, 15)));
        await RefusedAsync(BookingRefusal.NotAvailable, () => MoveAsync(Choice(clinic, 10) with { ScheduleSessionId = other.SessionId }));
        await SetDeadlineAsync(clinic, 1_000_000);
        await RefusedAsync(BookingRefusal.ChangeNotAllowed, () => MoveAsync(Choice(clinic, 11)));
        await SetDeadlineAsync(clinic, 6);

        // Its own time does not stand in its way, and the same request twice moves it once
        await MoveAsync(Choice(clinic, 10, 15), key);
        await MoveAsync(Choice(clinic, 10, 15), key);
        await RefusedAsync(BookingRefusal.ChangeNotAllowed, () => MoveAsync(Choice(clinic, 11)));

        var appointment = await InClinicAsync(clinic, context => context.Appointments.AsNoTracking().SingleAsync());
        appointment.Number.ShouldBe(number);
        appointment.Status.ShouldBe(AppointmentStatus.Pending);
        appointment.StartTime.ShouldBe(new TimeOnly(10, 15));
        appointment.EndTime.ShouldBe(new TimeOnly(10, 45));
        appointment.RescheduleCount.ShouldBe(1);
        var moved = await InClinicAsync(clinic, context => context.AppointmentStatusHistory.AsNoTracking()
            .SingleAsync(h => h.Action == AppointmentAction.Rescheduled));
        moved.OldStart.ShouldBe(At(Monday, 10).StartUtc);
        moved.NewStart.ShouldBe(At(Monday, 10, 15).StartUtc);
        (await MessagesAsync(clinic)).Last().ShouldBe(PatientMessage.Rescheduled);

        Task MoveAsync(SlotChoice choice, Guid? requestKey = null) => Bookings.RescheduleByPatientAsync(
            requestKey ?? Guid.NewGuid(), id, choice.ScheduleSessionId, choice.SessionDate, choice.StartUtc);
    }

    [Fact]
    public async Task A_Message_Should_Have_The_Number_And_Time_But_Nothing_Medical()
    {
        var clinic = await CreateOpenClinicAsync();
        var phone = NewPhone();
        using var session = ActFor(clinic);
        var number = await ConfirmAsync(await HoldAsync(clinic, 10, phone: phone));
        var id = await AppointmentIdAsync(clinic);
        var sms = Resolve<SmsScript>();

        await SendAsync(PatientMessage.Received);
        var text = sms.Sent.Last(m => m.Recipient == phone).Body;
        text.ShouldContain(number);
        text.ShouldContain("Monday 7 January at 10:00 am");
        text.ShouldContain("https://example.test/en/booking");
        text.ShouldNotContain("كشف");
        text.ShouldNotContain("Branch");

        // What is no longer true is not sent
        await Bookings.CancelByPatientAsync(id);
        var count = sms.Sent.Count(m => m.Recipient == phone);
        await SendAsync(PatientMessage.Received);
        sms.Sent.Count(m => m.Recipient == phone).ShouldBe(count);
        await SendAsync(PatientMessage.CancelledByPatient);
        sms.Sent.Last(m => m.Recipient == phone).Body.ShouldContain("cancelled");

        async Task SendAsync(PatientMessage message)
        {
            var payload = JsonSerializer.Serialize(new PatientNotification.Payload(id, message));
            using var unitOfWork = Resolve<IUnitOfWorkManager>().Begin(new UnitOfWorkOptions { IsTransactional = false });
            await Resolve<PatientNotification>().HandleAsync(
                Random.Shared.NextInt64(1L << 40, 1L << 50), payload, CancellationToken.None);
            await unitOfWork.CompleteAsync();
        }
    }

    [Fact]
    public async Task A_Corrected_Name_Keeps_One_Patient_Under_Both_Names()
    {
        var clinic = await CreateOpenClinicAsync();
        var phone = NewPhone();
        using (ActFor(clinic))
        {
            await ConfirmAsync(await HoldAsync(clinic, 10, phone: phone), patient: Mona with { FullName = "Mona Aly" });
            await InClinicAsync(clinic, async context =>
            {
                var patient = await context.TenantPatients.SingleAsync(p => p.FullName == "Mona Aly");
                patient.FullName = "Mona Ali";
                patient.NormalizedName = ArabicText.Normalize(patient.FullName);
                return await context.SaveChangesAsync();
            });
            await Bookings.BookByClinicAsync(Guid.NewGuid(), Choice(clinic, 11), false, phone,
                Mona with { FullName = "Mona Ali" }, ConsentChannel.Paper);
            await Bookings.BookByClinicAsync(Guid.NewGuid(), Choice(clinic, 12), false, phone,
                Mona with { FullName = "Mona Aly" }, ConsentChannel.Paper);
        }

        (await NumbersAsync(clinic)).ShouldBe(new[] { 1, 2 }); // The base class made number 1
        var patients = await InClinicAsync(clinic,
            context => context.Appointments.Select(a => a.TenantPatientId).ToListAsync());
        patients.Count.ShouldBe(3);
        patients.Distinct().Count().ShouldBe(1);
        (await InClinicAsync(clinic, context => context.Patients.Where(p => p.Phone == phone).Select(p => p.FullName).ToListAsync()))
            .ShouldBe(new[] { "Mona Aly" });
        (await InClinicAsync(clinic, context => context.PatientConsents.CountAsync(c => c.Phone == phone))).ShouldBe(3);
    }

    [Fact]
    public async Task An_Appointment_Should_Be_Found_Only_By_Its_Number_And_Phone_Together()
    {
        var clinic = await CreateOpenClinicAsync();
        var phone = NewPhone();
        string number;
        using (ActFor(clinic))
        {
            number = await ConfirmAsync(await HoldAsync(clinic, 10, phone: phone));
        }

        // As a visitor, who has no clinic
        var found = await Resolve<PhoneBookings>().FindAsync($" {number.ToLowerInvariant()} ", phone);
        found.Value.TenantId.ShouldBe(clinic.TenantId);
        (await Resolve<PhoneBookings>().FindAsync(number, NewPhone())).ShouldBeNull();
        (await Resolve<PhoneBookings>().FindAsync("ABCDEFGH", phone)).ShouldBeNull();
        (await Resolve<PhoneBookings>().FindAsync(null, phone)).ShouldBeNull();
    }

    private Task<long> AppointmentIdAsync(Clinic clinic)
    {
        return InClinicAsync(clinic, context => context.Appointments.Select(a => a.Id).SingleAsync());
    }

    private Task<int> SetDeadlineAsync(Clinic clinic, int hours)
    {
        return InClinicAsync(clinic,
            async context => (await context.Appointments.SingleAsync()).CancellationDeadlineHours = hours);
    }

    private Task<int[]> NumbersAsync(Clinic clinic)
    {
        return InClinicAsync(clinic,
            context => context.TenantPatients.OrderBy(p => p.PatientNumber).Select(p => p.PatientNumber).ToArrayAsync());
    }

    private Task<PatientMessage[]> MessagesAsync(Clinic clinic)
    {
        return InClinicAsync(clinic, async context => (await context.OutboxMessages.AsNoTracking()
                .Where(m => m.TenantId == clinic.TenantId && m.EventType == PatientNotification.Type)
                .OrderBy(m => m.Id).Select(m => m.PayloadJson).ToListAsync())
            .Select(p => JsonSerializer.Deserialize<PatientNotification.Payload>(p).Message).ToArray());
    }
}

using Abp.Domain.Entities;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Bookings;
using Nabda.Payments;
using Nabda.Scheduling;
using Nabda.Services;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

/// <summary>Deposits, receipts, what a clinic accepts, and refunds.</summary>
public class AppointmentPayment_Tests : OpenClinicSqlTestBase
{
    private const decimal Price = 300;
    private const decimal Deposit = 100;

    public AppointmentPayment_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
    }

    private AppointmentPaymentManager Payments => Resolve<AppointmentPaymentManager>();

    [Fact]
    public async Task A_Time_With_A_Deposit_Should_Be_Booked_By_The_Receipt_Only()
    {
        var clinic = await CreateDepositClinicAsync();
        using var session = ActFor(clinic);
        var phone = NewPhone();
        var hold = await HoldAsync(clinic, 10, phone: phone);
        hold.DepositDue.ShouldBe(Deposit);

        // Neither around the deposit nor around the code
        await RefusedAsync(BookingRefusal.NotAvailable, () => ConfirmAsync(hold));
        await RefusedAsync(BookingRefusal.PhoneNotVerified, () => BookAsync(hold));
        await RefusedAsync(BookingRefusal.PhoneNotVerified, async () =>
            await Bookings.StartPaymentAsync(hold.PublicId, hold.Token, await ProofAsync(NewPhone())));
        (await Bookings.FindPaymentDeadlineAsync(hold.PublicId, hold.Token)).ShouldBeNull();

        var until = await StartAsync(hold, phone);
        until.ShouldBeGreaterThan(hold.ExpiresAt.AddMinutes(15));
        (await Bookings.StartPaymentAsync(hold.PublicId, hold.Token, "used")).ShouldBe(until);
        (await Bookings.FindPaymentDeadlineAsync(hold.PublicId, hold.Token)).ShouldBe(until);

        var key = Guid.NewGuid();
        var number = await BookAsync(hold, key: key);
        (await BookAsync(hold, key: key)).ShouldBe(number);

        var (appointment, payment) = await SingleAsync(clinic);
        appointment.Status.ShouldBe(AppointmentStatus.Pending);
        appointment.PaymentStatus.ShouldBe(AppointmentPaymentStatus.PendingVerification);
        appointment.DepositDue.ShouldBe(Deposit);
        payment.Status.ShouldBe(AppointmentPaymentReview.Waiting);
        payment.ReceiptFileId.ShouldNotBeNull();
        payment.ReferenceNumber.ShouldBe("REF-1");

        // What was received differs from what the patient wrote
        await Payments.AcceptAsync(payment.Id, 120, "ref-2");
        await Payments.AcceptAsync(payment.Id, 120, "ref-2");
        (appointment, payment) = await SingleAsync(clinic);
        appointment.Status.ShouldBe(AppointmentStatus.Confirmed);
        appointment.PaymentStatus.ShouldBe(AppointmentPaymentStatus.PartiallyPaid);
        (payment.Amount, payment.ReferenceNumber).ShouldBe((120, "REF-2"));
        (await MessagesAsync(clinic)).ShouldBe(new[] { PatientMessage.Received, PatientMessage.Confirmed });
        (await InClinicAsync(clinic, c => c.PaymentVerificationLogs.OrderBy(l => l.Id).Select(l => l.ToStatus).ToListAsync()))
            .ShouldBe(new[] { AppointmentPaymentReview.Waiting, AppointmentPaymentReview.Accepted });
    }

    [Fact]
    public async Task Money_That_Is_On_Its_Way_When_The_Doctor_Leaves_Still_Makes_A_Booking()
    {
        var clinic = await CreateDepositClinicAsync((_, settings) => settings.AutoConfirm = true);
        using var session = ActFor(clinic);
        var (phone, late) = (NewPhone(), NewPhone());
        var hold = await HoldAsync(clinic, 10, phone: phone);
        await StartAsync(hold, phone);
        var notStarted = await HoldAsync(clinic, 11, phone: late);
        await Resolve<Nabda.Absences.EmergencyAbsenceManager>().CreateAsync(clinic.DoctorId, new Nabda.Absences.AbsenceDetails(
            "Ill", At(Monday, 0).StartUtc, At(Monday, 23).StartUtc.Value, Array.Empty<int>(), Array.Empty<int>()), 0);

        await RefusedAsync(BookingRefusal.NotAvailable, () => StartAsync(notStarted, late));
        await BookAsync(hold);

        var (appointment, payment) = await SingleAsync(clinic);
        appointment.Status.ShouldBe(AppointmentStatus.ReschedulingPending);
        await Payments.AcceptAsync(payment.Id, Deposit, "REF-1");
        var next = Monday.AddDays(7);
        await Bookings.ChooseAfterAbsenceAsync(
            Guid.NewGuid(), appointment.Id, clinic.BranchId, clinic.SessionId, next, At(next, 10).StartUtc);
        (await SingleAppointmentAsync(clinic)).Status.ShouldBe(AppointmentStatus.Confirmed);
    }

    [Fact]
    public async Task The_Limits_Of_A_Phone_Should_Be_Checked_Before_Any_Money_Is_Sent()
    {
        var clinic = await CreateDepositClinicAsync();
        using var session = ActFor(clinic);
        var phone = NewPhone();
        var first = await HoldAsync(clinic, 10, phone: phone);
        var second = await HoldAsync(clinic, 11, phone: phone);
        await StartAsync(first, phone);
        await BookAsync(first);

        await RefusedAsync(BookingRefusal.TooManyBookings, () => StartAsync(second, phone));

        // Nor by starting both before the first is booked
        phone = NewPhone();
        first = await HoldAsync(clinic, 12, phone: phone);
        second = await HoldAsync(clinic, 13, phone: phone);
        await StartAsync(first, phone);
        await RefusedAsync(BookingRefusal.TooManyBookings, () => StartAsync(second, phone));
        await BookAsync(first);
    }

    [Fact]
    public async Task A_Receipt_That_Is_Too_Late_Should_Leave_Nothing_Behind()
    {
        var clinic = await CreateDepositClinicAsync();
        using var session = ActFor(clinic);
        var phone = NewPhone();
        var hold = await HoldAsync(clinic, 10, phone: phone);
        await StartAsync(hold, phone);
        await InClinicAsync(clinic, async c =>
            (await c.AppointmentHolds.SingleAsync()).ExpiresAt = Abp.Timing.Clock.Now.AddSeconds(-1));

        await RefusedAsync(BookingRefusal.HoldExpired, () => BookAsync(hold));

        (await PaymentsAsync(clinic)).ShouldBeEmpty();
        (await InClinicAsync(clinic, c => c.StoredFiles.CountAsync(f => f.TenantId == clinic.TenantId))).ShouldBe(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task What_The_Patient_Read_About_The_Deposit_Should_Not_Change(bool keeps)
    {
        var clinic = await CreateDepositClinicAsync((_, settings) => settings.KeepDepositAfterDeadline = keeps);
        using var session = ActFor(clinic);
        var phone = NewPhone();
        var hold = await HoldAsync(clinic, 10, phone: phone);
        await StartAsync(hold, phone);
        var hours = await InClinicAsync(clinic, async c =>
        {
            var settings = await c.DoctorSettings.SingleAsync();
            settings.KeepDepositAfterDeadline = !keeps;

            return settings.CancellationDeadlineHours++;
        });
        await BookAsync(hold);

        var (appointment, payment) = await SingleAsync(clinic);
        (appointment.KeepDeposit, appointment.CancellationDeadlineHours).ShouldBe((keeps, hours));

        // If they do not come, it decides who has the money
        await Payments.AcceptAsync(payment.Id, Deposit, "REF-1");
        await InClinicAsync(clinic, async c => (await c.Appointments.SingleAsync()).Status = AppointmentStatus.NoShow);
        (await OwesAsync(clinic)).ShouldBe(!keeps);
    }

    [Fact]
    public async Task Patients_Who_Read_Nothing_About_A_Deposit_Should_Get_Their_Money_Back()
    {
        var clinic = await CreateDepositClinicAsync((_, settings) => settings.KeepDepositAfterDeadline = true);
        using var session = ActFor(clinic);
        await BookByClinicAsync(Choice(clinic, 10));

        (await SingleAppointmentAsync(clinic)).KeepDeposit.ShouldBeFalse();
    }

    [Fact]
    public async Task A_Part_Of_The_Deposit_Should_Be_Followed_By_The_Rest()
    {
        var clinic = await CreateDepositClinicAsync();
        using var session = ActFor(clinic);
        var payment = await BookWithReceiptAsync(clinic, 10);
        var id = payment.AppointmentId;
        // The clinic must decide first, or the price could be full before it has accepted what arrived
        await ShouldRefuseAsync(() => Payments.RecordAsync(Guid.NewGuid(), id, Cash(Price)));

        await Payments.AcceptAsync(payment.Id, 40, "REF-1");
        (await SingleAppointmentAsync(clinic)).Status.ShouldBe(AppointmentStatus.Pending);
        // One transfer, typed in another way
        await ShouldRefuseAsync(() => SendAgainAsync(id, "ref -\u0661"));
        await SendAgainAsync(id, "REF-2");
        await Payments.AcceptAsync((await PaymentsAsync(clinic)).Last().Id, 60, "REF-2");

        (await SingleAppointmentAsync(clinic)).Status.ShouldBe(AppointmentStatus.Confirmed);
        (await MessagesAsync(clinic)).ShouldBe(
            new[] { PatientMessage.Received, PatientMessage.DepositIncomplete, PatientMessage.Confirmed });
    }

    [Fact]
    public async Task A_Receipt_Should_Be_Decided_Once_While_The_Patient_Cancels()
    {
        var clinic = await CreateDepositClinicAsync();
        AppointmentPayment payment;
        using (ActFor(clinic))
        {
            payment = await BookWithReceiptAsync(clinic, 10);
        }

        var (turn, refused) = (-1, 0);
        await AllAtOnceAsync(clinic, 3, async () =>
        {
            try
            {
                await (Interlocked.Increment(ref turn) switch
                {
                    0 => Payments.AcceptAsync(payment.Id, Deposit, "REF-1"),
                    1 => Payments.RejectAsync(payment.Id, "Nothing arrived"),
                    _ => (Task)Bookings.CancelByClinicAsync(payment.AppointmentId, true, "Called")
                });
            }
            catch (UserFriendlyException)
            {
                Interlocked.Increment(ref refused);
            }
        });

        refused.ShouldBe(1);
        var (appointment, decided) = await SingleAsync(clinic);
        appointment.Status.ShouldBe(AppointmentStatus.CancelledByPatient);
        var isAccepted = decided.Status == AppointmentPaymentReview.Accepted;
        appointment.PaymentStatus.ShouldBe(
            isAccepted ? AppointmentPaymentStatus.PartiallyPaid : AppointmentPaymentStatus.Unpaid);
        (await OwesAsync(clinic)).ShouldBe(isAccepted);
    }

    [Fact]
    public async Task Without_An_Account_To_Send_Money_To_Patients_Should_Pay_At_The_Clinic()
    {
        var clinic = await CreateDepositClinicAsync(hasAccount: false);
        using var session = ActFor(clinic);
        var hold = await HoldAsync(clinic, 10);

        hold.DepositDue.ShouldBe(0);
        await ConfirmAsync(hold);
        (await BookByClinicAsync(Choice(clinic, 12))).ShouldNotBeNull();
    }

    [Fact]
    public async Task What_The_Doctor_Wants_To_Approve_Should_Still_Wait_After_The_Payment()
    {
        var clinic = await CreateDepositClinicAsync((service, _) => service.NeedsApproval = true);
        using var session = ActFor(clinic);
        var payment = await BookWithReceiptAsync(clinic, 10);

        await Payments.AcceptAsync(payment.Id, Deposit, "REF-1");

        var (appointment, _) = await SingleAsync(clinic);
        appointment.Status.ShouldBe(AppointmentStatus.Pending);
        await Bookings.ConfirmByClinicAsync(appointment.Id);
    }

    [Fact]
    public async Task A_Rejected_Receipt_Should_Keep_The_Time_And_Let_The_Patient_Try_Again_A_Few_Times()
    {
        var clinic = await CreateDepositClinicAsync();
        using var session = ActFor(clinic);
        var payment = await BookWithReceiptAsync(clinic, 10);
        var id = payment.AppointmentId;
        await ShouldRefuseAsync(() => SendAgainAsync(id, "REF-9")); // One is waiting

        for (var i = 1; i <= AppointmentPaymentManager.MaxRejectedReceipts; i++)
        {
            var waiting = (await PaymentsAsync(clinic)).Last();
            await ShouldRefuseAsync(() => Payments.RejectAsync(waiting.Id, " "));
            await Payments.RejectAsync(waiting.Id, "Nothing arrived");
            await Payments.RejectAsync(waiting.Id, "Nothing arrived");
            await ShouldRefuseAsync(() => Payments.AcceptAsync(waiting.Id, Deposit, "REF-1"));
            if (i < AppointmentPaymentManager.MaxRejectedReceipts)
            {
                await SendAgainAsync(id, "REF-1");
            }
        }

        await ShouldRefuseAsync(() => SendAgainAsync(id, "REF-1"));
        var appointment = await AppointmentAsync(clinic, id);
        appointment.Status.ShouldBe(AppointmentStatus.Pending);
        appointment.PaymentStatus.ShouldBe(AppointmentPaymentStatus.Unpaid);
        (await MessagesAsync(clinic)).Count(m => m == PatientMessage.PaymentRejected).ShouldBe(3);
    }

    [Fact]
    public async Task A_Reference_Should_Be_Accepted_Once_In_A_Clinic_Also_At_The_Same_Time()
    {
        var clinic = await CreateDepositClinicAsync();
        var other = await CreateDepositClinicAsync();
        List<AppointmentPayment> payments;
        using (ActFor(clinic))
        {
            // On two days, so that the booking locks do not meet
            payments = new() { await BookWithReceiptAsync(clinic, 10), await BookWithReceiptAsync(clinic, 10, Monday.AddDays(7)) };
        }

        var (turn, refused) = (-1, 0);
        await AllAtOnceAsync(clinic, 2, async () =>
        {
            try
            {
                await Payments.AcceptAsync(payments[Interlocked.Increment(ref turn)].Id, Deposit, "REF-1");
            }
            catch (UserFriendlyException)
            {
                Interlocked.Increment(ref refused);
            }
        });

        refused.ShouldBe(1);
        (await PaymentsAsync(clinic)).Count(p => p.Status == AppointmentPaymentReview.Accepted).ShouldBe(1);

        using (ActFor(other))
        {
            var payment = await BookWithReceiptAsync(other, 10);
            await Payments.AcceptAsync(payment.Id, Deposit, "REF-1");

            await Should.ThrowAsync<EntityNotFoundException>(() => Payments.RejectAsync(payments[0].Id, "Not mine"));
            await Should.ThrowAsync<EntityNotFoundException>(
                () => Payments.RefundAsync(Guid.NewGuid(), payments[0].Id, Cash(1), "Not mine"));
            await Should.ThrowAsync<EntityNotFoundException>(
                () => Payments.RecordAsync(Guid.NewGuid(), payments[0].AppointmentId, Cash(1)));
        }
    }

    [Fact]
    public async Task What_The_Reception_Records_Should_Count_Once_And_Never_Exceed_The_Price()
    {
        var clinic = await CreateDepositClinicAsync();
        using var session = ActFor(clinic);
        await BookByClinicAsync(Choice(clinic, 10));
        var id = (await SingleAppointmentAsync(clinic)).Id;

        var key = Guid.NewGuid();
        await Payments.RecordAsync(key, id, Cash(200));
        await Payments.RecordAsync(key, id, Cash(200));
        (await AppointmentAsync(clinic, id)).PaymentStatus.ShouldBe(AppointmentPaymentStatus.PartiallyPaid);

        await ShouldRefuseAsync(() => Payments.RecordAsync(Guid.NewGuid(), id, Cash(100.01m)));
        await ShouldRefuseAsync(() => Payments.RecordAsync(Guid.NewGuid(), id, Cash(0)));
        await ShouldRefuseAsync(() => Payments.RecordAsync(Guid.NewGuid(), id, Cash(1.005m)));
        await ShouldRefuseAsync(
            () => Payments.RecordAsync(Guid.NewGuid(), id, new PaidMoney(ClinicPaymentMethod.Wallet, 100, " ")));
        await Payments.RecordAsync(Guid.NewGuid(), id, new PaidMoney(ClinicPaymentMethod.InstaPay, 100, "x1"));

        (await AppointmentAsync(clinic, id)).PaymentStatus.ShouldBe(AppointmentPaymentStatus.Paid);
        (await PaymentsAsync(clinic)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task Refunds_Should_Never_Exceed_The_Payment_Also_At_The_Same_Time()
    {
        var clinic = await CreateDepositClinicAsync();
        long id;
        using (ActFor(clinic))
        {
            await BookByClinicAsync(Choice(clinic, 10));
            await Payments.RecordAsync(Guid.NewGuid(), (await SingleAppointmentAsync(clinic)).Id, Cash(300));
            id = (await PaymentsAsync(clinic)).Single().Id;

            var key = Guid.NewGuid();
            await Payments.RefundAsync(key, id, Cash(100), "Discount");
            await Payments.RefundAsync(key, id, Cash(100), "Discount");
            await ShouldRefuseAsync(() => Payments.RefundAsync(Guid.NewGuid(), id, Cash(200.01m), "Too much"));
            await ShouldRefuseAsync(() => Payments.RefundAsync(Guid.NewGuid(), id, Cash(10), null));
            (await SingleAppointmentAsync(clinic)).PaymentStatus.ShouldBe(AppointmentPaymentStatus.PartiallyRefunded);
        }

        var refused = 0;
        await AllAtOnceAsync(clinic, 3, async () =>
        {
            try
            {
                await Payments.RefundAsync(Guid.NewGuid(), id, Cash(200), "Cancelled");
            }
            catch (UserFriendlyException)
            {
                Interlocked.Increment(ref refused);
            }
        });

        refused.ShouldBe(2);
        (await InClinicAsync(clinic, c => c.PaymentRefunds.SumAsync(r => r.Amount))).ShouldBe(300);
        (await SingleAppointmentAsync(clinic)).PaymentStatus.ShouldBe(AppointmentPaymentStatus.Refunded);
    }

    [Theory]
    // Cancelled by the clinic, or in time by the patient: always back
    [InlineData(true, false, 0, true)]
    [InlineData(true, true, 0, true)]
    // Too late: as the patient was shown when they booked
    [InlineData(true, true, 100_000, false)]
    [InlineData(false, true, 100_000, true)]
    [InlineData(true, false, 100_000, true)]
    public async Task A_Cancellation_Should_Say_Whether_The_Money_Goes_Back(
        bool keeps, bool isForPatient, int deadlineHours, bool owes)
    {
        var clinic = await CreateDepositClinicAsync((_, settings) => settings.KeepDepositAfterDeadline = keeps);
        using var session = ActFor(clinic);
        var payment = await BookWithReceiptAsync(clinic, 10);
        // More hours than the settings allow, because the visit is years ahead
        await InClinicAsync(clinic, async c =>
            (await c.Appointments.SingleAsync()).CancellationDeadlineHours = deadlineHours);

        // The receipt is checked only after the cancellation
        await Bookings.CancelByClinicAsync(payment.AppointmentId, isForPatient, "test");
        (await OwesAsync(clinic)).ShouldBeFalse();
        await Payments.AcceptAsync(payment.Id, Deposit, "REF-1");

        (await SingleAppointmentAsync(clinic)).Status.ShouldNotBe(AppointmentStatus.Confirmed);
        (await OwesAsync(clinic)).ShouldBe(owes);
        await Payments.RefundAsync(Guid.NewGuid(), payment.Id, Cash(Deposit), "Cancelled");
        (await OwesAsync(clinic)).ShouldBeFalse();
    }

    private static PaidMoney Cash(decimal amount) => new(ClinicPaymentMethod.Cash, amount, null);

    private static Stream Receipt() => new MemoryStream(Encoding.ASCII.GetBytes("%PDF-1.7\n%%EOF"));

    private static Task ShouldRefuseAsync(Func<Task> work) => Should.ThrowAsync<UserFriendlyException>(work);

    private async Task<DateTime> StartAsync(HeldSlot hold, string phone)
    {
        return await Bookings.StartPaymentAsync(hold.PublicId, hold.Token, await ProofAsync(phone));
    }

    private Task<string> BookAsync(HeldSlot hold, Guid? key = null)
    {
        return Payments.BookAsync(key ?? Guid.NewGuid(), hold.PublicId, hold.Token, Mona,
            new PaidMoney(ClinicPaymentMethod.Wallet, Deposit, " ref-1 "), Receipt());
    }

    private async Task<AppointmentPayment> BookWithReceiptAsync(Clinic clinic, int hour, DateOnly? date = null)
    {
        var phone = NewPhone();
        var choice = Choice(clinic, hour) with
        {
            SessionDate = date ?? Monday, StartUtc = At(date ?? Monday, hour).StartUtc
        };
        var hold = await Bookings.HoldAsync(Guid.NewGuid(), choice, phone);
        await StartAsync(hold, phone);
        await BookAsync(hold);

        return (await PaymentsAsync(clinic)).Last();
    }

    private Task SendAgainAsync(long appointmentId, string reference)
    {
        return Payments.SendReceiptAsync(
            appointmentId, new PaidMoney(ClinicPaymentMethod.Wallet, Deposit, reference), Receipt());
    }

    private Task<List<AppointmentPayment>> PaymentsAsync(Clinic clinic)
    {
        return InClinicAsync(clinic, c => c.AppointmentPayments.AsNoTracking().OrderBy(p => p.Id).ToListAsync());
    }

    private Task<Appointment> SingleAppointmentAsync(Clinic clinic)
    {
        return InClinicAsync(clinic, c => c.Appointments.AsNoTracking().SingleAsync());
    }

    private Task<Appointment> AppointmentAsync(Clinic clinic, long id)
    {
        return InClinicAsync(clinic, c => c.Appointments.AsNoTracking().SingleAsync(a => a.Id == id));
    }

    private async Task<(Appointment, AppointmentPayment)> SingleAsync(Clinic clinic)
    {
        return (await SingleAppointmentAsync(clinic), (await PaymentsAsync(clinic)).Single());
    }

    private Task<bool> OwesAsync(Clinic clinic)
    {
        return InClinicAsync(clinic, c => c.Appointments.Where(Appointment.OwesRefund).AnyAsync());
    }

    private Task<List<PatientMessage>> MessagesAsync(Clinic clinic)
    {
        return InClinicAsync(clinic, async c =>
        {
            var messages = await c.OutboxMessages.AsNoTracking()
                .Where(m => m.TenantId == clinic.TenantId && m.EventType == PatientNotification.Type)
                .OrderBy(m => m.Id).Select(m => m.PayloadJson).ToListAsync();

            return messages.Select(m => System.Text.Json.JsonSerializer.Deserialize<PatientNotification.Payload>(m).Message)
                .ToList();
        });
    }

    private async Task<Clinic> CreateDepositClinicAsync(
        Action<Service, DoctorSettings> change = null, bool hasAccount = true)
    {
        var clinic = await CreateOpenClinicAsync((service, settings) =>
        {
            (service.Price, service.PaymentPolicy, service.DepositAmount) = (Price, PaymentPolicy.Deposit, Deposit);
            settings.AutoConfirm = true;
            change?.Invoke(service, settings);
        });
        if (hasAccount)
        {
            await InClinicAsync(clinic, context => Task.FromResult(context.Add(new ClinicPaymentAccount
            {
                TenantId = clinic.TenantId, Method = ClinicPaymentMethod.Wallet, AccountNumber = "01000000000",
                AccountName = "Clinic"
            })));
        }

        return clinic;
    }
}

using Abp.Domain.Entities;
using Abp.Runtime.Session;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Bookings;
using Nabda.Payments;
using Nabda.Reports;
using Nabda.Reports.Dto;
using Nabda.Scheduling;
using Nabda.Services;
using Nabda.Timing;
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
public class AppointmentPayment_Tests : OpenClinicSqlTestBase, IDisposable
{
    private const decimal Price = 300;
    private const decimal Deposit = 100;

    private readonly IClockProvider _originalClock = Clock.Provider;

    private TestClock Time { get; } = new();

    public AppointmentPayment_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
        Clock.Provider = Time;
    }

    public void Dispose()
    {
        Clock.Provider = _originalClock;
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
    public async Task A_Charge_Should_Add_To_What_The_Patient_Pays_And_Count_Once()
    {
        var clinic = await CreateDepositClinicAsync();
        using var session = ActFor(clinic);
        await BookByClinicAsync(Choice(clinic, 10));
        var id = (await SingleAppointmentAsync(clinic)).Id;
        await Payments.RecordAsync(Guid.NewGuid(), id, Cash(Price));

        var key = Guid.NewGuid();
        await Payments.AddChargeAsync(key, id, " Injection ", 50);
        await Payments.AddChargeAsync(key, id, " Injection ", 50);
        await Payments.AddChargeAsync(Guid.NewGuid(), id, "Dressing", 20.5m);
        foreach (var (description, amount) in new[] { (" ", 5m), (new string('x', 201), 5), ("x", 0), ("x", -1), ("x", 1.005m), ("x", 1_000_000) })
        {
            await ShouldRefuseAsync(() => Payments.AddChargeAsync(Guid.NewGuid(), id, description, amount));
        }

        var appointment = await AppointmentAsync(clinic, id);
        (appointment.Price, appointment.ExtraCharges).ShouldBe((Price, 70.5m));
        appointment.PaymentStatus.ShouldBe(AppointmentPaymentStatus.PartiallyPaid);
        await ShouldRefuseAsync(() => Payments.RecordAsync(Guid.NewGuid(), id, Cash(70.51m)));
        await Payments.RecordAsync(Guid.NewGuid(), id, Cash(70.5m));
        (await AppointmentAsync(clinic, id)).PaymentStatus.ShouldBe(AppointmentPaymentStatus.Paid);

        // Paid, so the money goes back first
        var charges = await ChargesAsync(clinic);
        charges.Select(c => c.Description).ShouldBe(new[] { "Injection", "Dressing" });
        await ShouldRefuseAsync(() => Payments.VoidChargeAsync(charges[0].Id, " "));
        await ShouldRefuseAsync(() => Payments.VoidChargeAsync(charges[0].Id, "Mistake"));
        await Payments.RefundAsync(Guid.NewGuid(), (await PaymentsAsync(clinic))[0].Id, Cash(50), "Mistake");
        await Payments.VoidChargeAsync(charges[0].Id, "Mistake");
        await Payments.VoidChargeAsync(charges[0].Id, "Again");

        (await AppointmentAsync(clinic, id)).ExtraCharges.ShouldBe(20.5m);
        var voided = (await ChargesAsync(clinic))[0];
        (voided.VoidedAt != null, voided.VoidReason).ShouldBe((true, "Mistake"));

        // The figures count the live charge and not the voided one
        await InClinicAsync(clinic, c => c.Database.ExecuteSqlAsync(
            $"UPDATE Appointments SET Status = {(int)AppointmentStatus.Completed} WHERE Id = {id}"));
        var staff = await CreateStaffAsync(clinic, PermissionNames.Clinic_Reports);
        using var signedIn = Resolve<IAbpSession>().Use(clinic.TenantId, staff);
        var month = new GetMonthlyReportDto { Year = Monday.Year, Month = Monday.Month };
        (await Resolve<IReportAppService>().GetMonthAsync(month)).CompletedValue.ShouldBe(Price + 20.5m);
        Time.Offset = At(Monday, 10).StartUtc.Value - DateTime.UtcNow;
        var figures = (await Resolve<IDashboardAppService>().GetClinicAsync()).Figures;
        (figures.ValueToday, figures.ValueThisMonth).ShouldBe((Price + 20.5m, Price + 20.5m));
    }

    [Fact]
    public async Task A_Charge_Needs_A_Confirmed_Appointment_Of_The_Own_Clinic()
    {
        var clinic = await CreateDepositClinicAsync();
        var other = await CreateDepositClinicAsync();
        long id;
        using (ActFor(clinic))
        {
            var payment = await BookWithReceiptAsync(clinic, 10);
            id = payment.AppointmentId;
            await ShouldRefuseAsync(() => Payments.AddChargeAsync(Guid.NewGuid(), id, "x", 5)); // Pending
            await Payments.AcceptAsync(payment.Id, Deposit, "REF-1");
            await Payments.AddChargeAsync(Guid.NewGuid(), id, "x", 5);
        }

        var charge = (await ChargesAsync(clinic)).Single();
        using (ActFor(other))
        {
            await Should.ThrowAsync<EntityNotFoundException>(() => Payments.AddChargeAsync(Guid.NewGuid(), id, "x", 5));
            await Should.ThrowAsync<EntityNotFoundException>(() => Payments.VoidChargeAsync(charge.Id, "Not mine"));
        }

        using (ActFor(clinic))
        {
            await Bookings.CancelByClinicAsync(id, false, "Ill");
            await ShouldRefuseAsync(() => Payments.AddChargeAsync(Guid.NewGuid(), id, "x", 5));
            (await OwesAsync(clinic)).ShouldBeTrue();
            await Payments.VoidChargeAsync(charge.Id, "Cancelled");
            (await SingleAppointmentAsync(clinic)).ExtraCharges.ShouldBe(0);
        }
    }

    [Fact]
    public async Task Paying_And_Voiding_At_The_Same_Time_Should_Never_Leave_Too_Much_Money()
    {
        var clinic = await CreateDepositClinicAsync();
        long id;
        using (ActFor(clinic))
        {
            await BookByClinicAsync(Choice(clinic, 10));
            id = (await SingleAppointmentAsync(clinic)).Id;
            await Payments.AddChargeAsync(Guid.NewGuid(), id, "Injection", 50);
        }

        var charge = (await ChargesAsync(clinic)).Single();
        var (turn, refused) = (-1, 0);
        await AllAtOnceAsync(clinic, 2, async () =>
        {
            try
            {
                await (Interlocked.Increment(ref turn) == 0
                    ? Payments.RecordAsync(Guid.NewGuid(), id, Cash(Price + 50))
                    : Payments.VoidChargeAsync(charge.Id, "Mistake"));
            }
            catch (UserFriendlyException)
            {
                Interlocked.Increment(ref refused);
            }
        });

        refused.ShouldBe(1);
        var paid = (await PaymentsAsync(clinic)).Sum(p => p.Amount);
        paid.ShouldBeLessThanOrEqualTo((await SingleAppointmentAsync(clinic)).TotalPrice);
    }

    private Task<List<AppointmentCharge>> ChargesAsync(Clinic clinic)
    {
        return InClinicAsync(clinic, c => c.AppointmentCharges.AsNoTracking().OrderBy(x => x.Id).ToListAsync());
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

    [Fact]
    public async Task An_Account_Should_Be_Hidden_From_The_Limit_Until_The_Next_Month()
    {
        var clinic = await CreateDepositClinicAsync();
        using var session = ActFor(clinic);
        var account = await AccountAsync(clinic, a => a.MonthlyLimit = 250);

        // What waits or is not linked does not count, nor what was rejected
        var rejected = await BookWithReceiptAsync(clinic, 10, Monday.AddDays(7), account);
        await Payments.RejectAsync(rejected.Id, "No money");
        var unknown = await BookWithReceiptAsync(clinic, 10);
        await Payments.AcceptAsync(unknown.Id, 300, "A-0");
        var payment = await BookWithReceiptAsync(clinic, 11, accountId: account);
        (await UsedAsync(account)).ShouldBe(0);

        await Payments.AcceptAsync(payment.Id, 200, "A-1");
        (await UsedAsync(account)).ShouldBe(200);
        (await VisibleAsync()).ShouldBe(new[] { account });

        await Payments.RecordAsync(Guid.NewGuid(), payment.AppointmentId, Wallet(50, "A-2", account));
        (await VisibleAsync()).ShouldBeEmpty();
        (await HoldAsync(clinic, 12, phone: NewPhone())).DepositDue.ShouldBe(0);

        // The money did come in
        await Payments.RefundAsync(Guid.NewGuid(), payment.Id, Cash(200), "Cancelled");
        (await UsedAsync(account)).ShouldBe(250);

        var second = await AddAccountAsync(clinic);
        (await VisibleAsync()).ShouldBe(new[] { second });
        (await HoldAsync(clinic, 13, phone: NewPhone())).DepositDue.ShouldBe(Deposit);

        // By itself, but not the one that the clinic paused
        await AccountAsync(clinic, a => a.IsActive = false, second);
        var today = EgyptTime.Today(DateTime.UtcNow);
        var next = new DateTime(today.Year, today.Month, 1).AddMonths(1);
        Time.Offset = EgyptTime.ToUtcBoundary(next).AddMinutes(1) - DateTime.UtcNow;
        (await UsedAsync(account)).ShouldBe(0);
        (await VisibleAsync()).ShouldBe(new[] { account });
    }

    [Fact]
    public async Task A_Month_Should_Start_At_Midnight_In_Egypt()
    {
        var clinic = await CreateDepositClinicAsync();
        using var session = ActFor(clinic);
        var account = await AccountAsync(clinic);
        var payment = await BookWithReceiptAsync(clinic, 10, accountId: account);
        await Payments.AcceptAsync(payment.Id, Deposit, "A-1");
        var today = EgyptTime.Today(DateTime.UtcNow);
        var start = EgyptTime.ToUtcBoundary(new DateTime(today.Year, today.Month, 1));

        foreach (var (time, used) in new[] { (start.AddSeconds(-1), 0m), (start, Deposit) })
        {
            await InClinicAsync(clinic, async c =>
                (await c.AppointmentPayments.SingleAsync(p => p.Id == payment.Id)).CreationTime = time);
            (await UsedAsync(account)).ShouldBe(used);
        }
    }

    [Fact]
    public async Task A_Receipt_Should_Arrive_Whatever_Happened_To_Its_Account()
    {
        var other = await CreateDepositClinicAsync();
        var foreign = await AccountAsync(other);
        var clinic = await CreateDepositClinicAsync();
        using var session = ActFor(clinic);
        var paused = await AccountAsync(clinic, a => a.IsActive = false);
        var deleted = await AddAccountAsync(clinic);
        await InClinicAsync(clinic, async c => c.Remove(await c.ClinicPaymentAccounts.SingleAsync(a => a.Id == deleted)));
        var shown = await AddAccountAsync(clinic, ClinicPaymentMethod.InstaPay);

        // The method is that of the account
        var payment = await BookWithReceiptAsync(clinic, 12, accountId: paused, method: ClinicPaymentMethod.InstaPay);
        (payment.PaymentAccountId, payment.Method).ShouldBe((paused, ClinicPaymentMethod.Wallet));
        foreach (var (id, hour) in new[] { (deleted, 10), (foreign, 11) })
        {
            var unknown = await BookWithReceiptAsync(clinic, hour, accountId: id, method: ClinicPaymentMethod.InstaPay);
            (unknown.PaymentAccountId, unknown.Method).ShouldBe((null, ClinicPaymentMethod.InstaPay));
        }

        // The clinic has to choose a right one
        await ShouldRefuseAsync(() => Payments.AcceptAsync(payment.Id, Deposit, "A-1", foreign));
        await ShouldRefuseAsync(() => Payments.AcceptAsync(payment.Id, Deposit, "A-1", shown));
        await Payments.AcceptAsync(payment.Id, Deposit, "A-1");
        (await PaymentsAsync(clinic)).Single(p => p.Id == payment.Id).PaymentAccountId.ShouldBe(paused);
        foreach (var money in new[] { Wallet(5, "A-2", foreign), Wallet(5, "A-2", shown), Cash(5) with { AccountId = paused } })
        {
            await ShouldRefuseAsync(() => Payments.RecordAsync(Guid.NewGuid(), payment.AppointmentId, money));
        }

        await Payments.RecordAsync(Guid.NewGuid(), payment.AppointmentId, Wallet(5, "A-2", paused));
        (await PaymentsAsync(clinic)).Last().PaymentAccountId.ShouldBe(paused);
    }

    /// <summary>Otherwise a payment that an offline device sends again after an update would be refused.</summary>
    [Fact]
    public void Cash_Should_Have_The_Same_Content_As_Before_Accounts_Were_Known()
    {
        System.Text.Json.JsonSerializer.Serialize(Cash(5))
            .ShouldBe("{\"Method\":3,\"Amount\":5,\"Reference\":null}");
    }

    private static PaidMoney Wallet(decimal amount, string reference, int accountId) =>
        new(ClinicPaymentMethod.Wallet, amount, reference, accountId);

    private Task<int[]> VisibleAsync()
    {
        return Resolve<BookingTransaction>().ReadAsync(async () =>
            (await Resolve<PaymentAccountUsage>().GetVisibleAsync()).Select(a => a.Id).ToArray());
    }

    private Task<decimal> UsedAsync(int accountId)
    {
        return Resolve<BookingTransaction>().ReadAsync(async () =>
            (await Resolve<PaymentAccountUsage>().GetUsedAsync(new[] { accountId })).GetValueOrDefault(accountId));
    }

    /// <summary>Changes an account, the first one by default.</summary>
    private Task<int> AccountAsync(Clinic clinic, Action<ClinicPaymentAccount> change = null, int? id = null)
    {
        return InClinicAsync(clinic, async c =>
        {
            var account = await c.ClinicPaymentAccounts.OrderBy(a => a.Id).FirstAsync(a => id == null || a.Id == id);
            change?.Invoke(account);

            return account.Id;
        });
    }

    private async Task<int> AddAccountAsync(Clinic clinic, ClinicPaymentMethod method = ClinicPaymentMethod.Wallet)
    {
        await InClinicAsync(clinic, c => Task.FromResult(c.Add(new ClinicPaymentAccount
        {
            TenantId = clinic.TenantId, Method = method, AccountNumber = "second", AccountName = "Clinic"
        })));

        return await InClinicAsync(clinic, c => c.ClinicPaymentAccounts.MaxAsync(a => a.Id));
    }

    private static PaidMoney Cash(decimal amount) => new(ClinicPaymentMethod.Cash, amount, null);

    private static Stream Receipt() => new MemoryStream(Encoding.ASCII.GetBytes("%PDF-1.7\n%%EOF"));

    private static Task ShouldRefuseAsync(Func<Task> work) => Should.ThrowAsync<UserFriendlyException>(work);

    private async Task<DateTime> StartAsync(HeldSlot hold, string phone)
    {
        return await Bookings.StartPaymentAsync(hold.PublicId, hold.Token, await ProofAsync(phone));
    }

    private Task<string> BookAsync(
        HeldSlot hold, Guid? key = null, int? accountId = null, ClinicPaymentMethod method = ClinicPaymentMethod.Wallet)
    {
        return Payments.BookAsync(key ?? Guid.NewGuid(), hold.PublicId, hold.Token, Mona,
            new PaidMoney(method, Deposit, " ref-1 ", accountId), Receipt());
    }

    private async Task<AppointmentPayment> BookWithReceiptAsync(
        Clinic clinic, int hour, DateOnly? date = null, int? accountId = null,
        ClinicPaymentMethod method = ClinicPaymentMethod.Wallet)
    {
        var phone = NewPhone();
        var choice = Choice(clinic, hour) with
        {
            SessionDate = date ?? Monday, StartUtc = At(date ?? Monday, hour).StartUtc
        };
        var hold = await Bookings.HoldAsync(Guid.NewGuid(), choice, phone);
        await StartAsync(hold, phone);
        await BookAsync(hold, accountId: accountId, method: method);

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

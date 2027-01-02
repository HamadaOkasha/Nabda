using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Runtime.Session;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Absences;
using Nabda.Bookings;
using Nabda.Files;
using Nabda.Notifications;
using Nabda.Outbox;
using Nabda.Patients;
using Nabda.Scheduling;
using Nabda.Services;
using Nabda.Validation;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace Nabda.Payments;

/// <summary>Money that was sent or handed over.</summary>
/// <param name="Reference">Null for cash.</param>
/// <param name="AccountId">
/// Of the clinic, if it is known. Left out when null, so that a request from before it existed still has the same content
/// when it is sent again: see <see cref="BookingTransaction.RunOnceAsync"/>.
/// </param>
public record PaidMoney(
    ClinicPaymentMethod Method,
    decimal Amount,
    string Reference,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? AccountId = null);

/// <summary>
/// The money of the current clinic's appointments: receipts of patients, what the clinic accepts, and refunds. Call it
/// outside a unit of work, like <see cref="BookingManager"/>, whose locks it shares: a payment and a cancellation of the
/// same appointment never run together.
/// </summary>
public class AppointmentPaymentManager : DomainService
{
    public const string ReferenceIndex = "UX_AppointmentPayments_Reference";

    /// <summary>After as many rejected receipts, the patient has to call.</summary>
    public const int MaxRejectedReceipts = 3;

    private readonly BookingTransaction _transaction;
    private readonly BookingManager _bookings;
    private readonly AbsenceRecords _absences;
    private readonly AppointmentManager _appointmentManager;
    private readonly StoredFileManager _files;
    private readonly IOutbox _outbox;
    private readonly IDatabaseErrors _errors;
    private readonly IRepository<Appointment, long> _appointments;
    private readonly IRepository<AppointmentPayment, long> _payments;
    private readonly IRepository<PaymentRefund, long> _refunds;
    private readonly IRepository<AppointmentCharge, long> _charges;
    private readonly IRepository<PaymentVerificationLog, long> _log;
    private readonly IRepository<ScheduleSession> _sessions;
    private readonly IRepository<ClinicPaymentAccount> _accounts;

    public IAbpSession AbpSession { get; set; } = NullAbpSession.Instance;

    public AppointmentPaymentManager(
        BookingTransaction transaction,
        BookingManager bookings,
        AbsenceRecords absences,
        AppointmentManager appointmentManager,
        StoredFileManager files,
        IOutbox outbox,
        IDatabaseErrors errors,
        IRepository<Appointment, long> appointments,
        IRepository<AppointmentPayment, long> payments,
        IRepository<PaymentRefund, long> refunds,
        IRepository<AppointmentCharge, long> charges,
        IRepository<PaymentVerificationLog, long> log,
        IRepository<ScheduleSession> sessions,
        IRepository<ClinicPaymentAccount> accounts)
    {
        _transaction = transaction;
        _bookings = bookings;
        _absences = absences;
        _appointmentManager = appointmentManager;
        _files = files;
        _outbox = outbox;
        _errors = errors;
        _appointments = appointments;
        _payments = payments;
        _refunds = refunds;
        _charges = charges;
        _log = log;
        _sessions = sessions;
        _accounts = accounts;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <summary>Whether the patient can send a receipt now. Call it in a unit of work.</summary>
    public async Task<bool> CanSendReceiptAsync(Appointment appointment)
    {
        // Without a time there is nothing to pay for yet
        if (!Appointment.OpenStatuses.Contains(appointment.Status) || appointment.DepositDue == 0 ||
            appointment.Status == AppointmentStatus.ReschedulingPending)
        {
            return false;
        }

        var payments = await GetPaymentsAsync(appointment.Id);

        return payments.All(p => p.Status != AppointmentPaymentReview.Waiting) &&
               payments.Count(p => p.Status == AppointmentPaymentReview.Rejected) < MaxRejectedReceipts &&
               await GetHeldAsync(payments) < appointment.DepositDue;
    }

    /// <summary>
    /// Turns a hold that <see cref="BookingManager.StartPaymentAsync"/> has extended into an appointment, together with
    /// the receipt. It waits for the clinic, which has to see the money first.
    /// </summary>
    /// <param name="receipt">Can be read again from its start.</param>
    /// <returns>The number of the appointment.</returns>
    public Task<string> BookAsync(
        Guid key, Guid publicId, string token, PatientDetails patient, PaidMoney money, Stream receipt)
    {
        var reference = Check(money, isTransfer: true);

        return _bookings.ConfirmPaidHoldAsync(
            key, publicId, token, patient, appointment => AddReceiptAsync(appointment, money, reference, receipt));
    }

    /// <summary>
    /// Another receipt for an appointment, after one that the clinic did not accept. The caller has proven the phone.
    /// </summary>
    /// <param name="receipt">Can be read again from its start.</param>
    public async Task SendReceiptAsync(long appointmentId, PaidMoney money, Stream receipt)
    {
        var reference = Check(money, isTransfer: true);

        await ChangeAsync(appointmentId, async (_, appointment) =>
        {
            if (!await CanSendReceiptAsync(appointment))
            {
                throw new UserFriendlyException(L("ReceiptNotExpected"));
            }

            await AddReceiptAsync(appointment, money, reference, receipt);
            await _outbox.EnqueueAsync(StaffNotice.Type, new StaffNotice.Payload(Notices.NewReceipt, appointment.Id));
        });
    }

    /// <summary>
    /// The clinic has seen the money. An appointment that waited only for it is confirmed. Doing it again changes nothing.
    /// </summary>
    /// <param name="amount">What was received, which can differ from what the patient wrote. So can the reference.</param>
    /// <param name="accountId">Where it arrived. Null to keep what the patient said.</param>
    public async Task AcceptAsync(long paymentId, decimal amount, string reference, int? accountId = null)
    {
        await ReviewAsync(paymentId, AppointmentPaymentReview.Accepted, async (context, appointment, payment) =>
        {
            var checkedReference = Check(new PaidMoney(payment.Method, amount, reference), isTransfer: true);
            await RequireRoomAsync(appointment, amount);
            await RequireNewReferenceAsync(payment.Method, checkedReference, payment.Id);

            if (accountId != null)
            {
                await RequireAccountAsync(accountId, payment.Method);
                payment.PaymentAccountId = accountId;
            }

            payment.Amount = amount;
            payment.ReferenceNumber = checkedReference;
            await SetStatusAsync(payment, AppointmentPaymentReview.Accepted, null);
            if (await ConfirmIfPaidAsync(context, appointment))
            {
                return; // They were told that it is confirmed
            }

            if (appointment.Status == AppointmentStatus.Pending && await CanSendReceiptAsync(appointment))
            {
                await NotifyAsync(appointment, PatientMessage.DepositIncomplete);
            }
            else if (Appointment.OpenStatuses.Contains(appointment.Status))
            {
                await NotifyAsync(appointment, PatientMessage.PaymentAccepted);
            }
        });
    }

    /// <summary>The patient is told, and can send another. Doing it again changes nothing.</summary>
    public async Task RejectAsync(long paymentId, string reason)
    {
        await ReviewAsync(paymentId, AppointmentPaymentReview.Rejected, async (_, appointment, payment) =>
        {
            payment.RejectReason = CheckReason(reason);
            await SetStatusAsync(payment, AppointmentPaymentReview.Rejected, payment.RejectReason);
            if (Appointment.OpenStatuses.Contains(appointment.Status))
            {
                await NotifyAsync(appointment, PatientMessage.PaymentRejected);
            }
        });
    }

    /// <summary>
    /// The clinic writes down what it was paid, mostly cash. Also for an appointment that was cancelled, for money that
    /// came too late and has to go back.
    /// </summary>
    public async Task RecordAsync(Guid key, long appointmentId, PaidMoney money)
    {
        var reference = Check(money, isTransfer: false);
        var current = await GetAsync(appointmentId);

        await ExplainAsync(() => _transaction.RunOnceAsync(
            new IdempotentRequest("RecordPayment", key, new { appointmentId, money }),
            current.DoctorId,
            BookingManager.GetDates(current),
            async context =>
            {
                var appointment = await GetLockedAsync(context, appointmentId);
                if ((await GetPaymentsAsync(appointmentId)).Any(p => p.Status == AppointmentPaymentReview.Waiting))
                {
                    // Otherwise the price could be full before the clinic accepts what has already arrived
                    throw new UserFriendlyException(L("ReviewReceiptFirst"));
                }

                await RequireRoomAsync(appointment, money.Amount);
                await RequireNewReferenceAsync(money.Method, reference, null);
                await RequireAccountAsync(money.AccountId, money.Method);
                var id = await AddAsync(new AppointmentPayment
                {
                    TenantId = appointment.TenantId,
                    AppointmentId = appointment.Id,
                    Method = money.Method,
                    PaymentAccountId = money.AccountId,
                    Amount = money.Amount,
                    ReferenceNumber = reference,
                    SentBy = AppointmentActor.Staff,
                    Status = AppointmentPaymentReview.Accepted,
                    CreationTime = context.At
                });
                await ConfirmIfPaidAsync(context, appointment);
                await UpdateStatusAsync(appointment);

                return id.ToString(CultureInfo.InvariantCulture);
            }));
    }

    /// <summary>Writes down money that was given back.</summary>
    public async Task RefundAsync(Guid key, long paymentId, PaidMoney money, string reason)
    {
        var reference = Check(money, isTransfer: false);
        var checkedReason = CheckReason(reason);
        var payment = await FindPaymentAsync(paymentId);
        var current = await GetAsync(payment.AppointmentId);

        await _transaction.RunOnceAsync(
            new IdempotentRequest("RefundPayment", key, new { paymentId, money, checkedReason }),
            current.DoctorId,
            BookingManager.GetDates(current),
            async context =>
            {
                var appointment = await GetLockedAsync(context, current.Id);
                payment = await _payments.GetAsync(paymentId);
                var refunded = await (await _refunds.GetAllAsync())
                    .Where(r => r.AppointmentPaymentId == paymentId).SumAsync(r => r.Amount);
                if (payment.Status != AppointmentPaymentReview.Accepted || refunded + money.Amount > payment.Amount)
                {
                    throw new UserFriendlyException(L("RefundTooMuch"));
                }

                var id = await _refunds.InsertAndGetIdAsync(new PaymentRefund
                {
                    TenantId = payment.TenantId,
                    AppointmentPaymentId = paymentId,
                    Amount = money.Amount,
                    Method = money.Method,
                    ReferenceNumber = reference,
                    Reason = checkedReason
                });
                await UpdateStatusAsync(appointment);
                await NotifyAsync(appointment, PatientMessage.Refunded);

                return id.ToString(CultureInfo.InvariantCulture);
            });
    }

    /// <summary>
    /// Adds to what a visit or a follow-up costs. The patient pays it at the clinic, like the rest of the price.
    /// </summary>
    public async Task AddChargeAsync(Guid key, long appointmentId, string description, decimal amount)
    {
        description = description?.Trim();
        if (string.IsNullOrEmpty(description) || description.Length > AppointmentCharge.MaxDescriptionLength)
        {
            throw new UserFriendlyException(L("ChargeDescriptionRequired"));
        }

        if (amount <= 0 || amount > Service.MaxPrice || decimal.Round(amount, 2) != amount)
        {
            throw new UserFriendlyException(L("ClinicPaymentAmountInvalid"));
        }

        var current = await GetAsync(appointmentId);
        await _transaction.RunOnceAsync(
            new IdempotentRequest("AddCharge", key, new { appointmentId, description, amount }),
            current.DoctorId,
            BookingManager.GetDates(current),
            async context =>
            {
                var appointment = await GetLockedAsync(context, appointmentId);
                if (appointment.Status != AppointmentStatus.Confirmed && appointment.Status != AppointmentStatus.Completed)
                {
                    throw new UserFriendlyException(L("ChargeNotPossible"));
                }

                if (appointment.ExtraCharges + amount > Service.MaxPrice)
                {
                    throw new UserFriendlyException(L("ClinicPaymentAmountInvalid"));
                }

                var id = await _charges.InsertAndGetIdAsync(new AppointmentCharge
                {
                    TenantId = appointment.TenantId,
                    AppointmentId = appointmentId,
                    Description = description,
                    Amount = amount,
                    CreationTime = context.At
                });
                appointment.ExtraCharges += amount;
                await UpdateStatusAsync(appointment);

                return id.ToString(CultureInfo.InvariantCulture);
            });
    }

    /// <summary>Takes back a charge that was a mistake. Doing it again changes nothing.</summary>
    public async Task VoidChargeAsync(long chargeId, string reason)
    {
        var checkedReason = CheckReason(reason);
        var appointmentId = (await _transaction.ReadAsync(() => _charges.GetAsync(chargeId))).AppointmentId;

        await ChangeAsync(appointmentId, async (context, appointment) =>
        {
            var charge = await _charges.GetAsync(chargeId);
            if (charge.VoidedAt != null)
            {
                return;
            }

            var payments = await GetPaymentsAsync(appointmentId);
            if (payments.Any(p => p.Status == AppointmentPaymentReview.Waiting))
            {
                throw new UserFriendlyException(L("ReviewReceiptFirst"));
            }

            if (await GetHeldAsync(payments) > appointment.TotalPrice - charge.Amount)
            {
                throw new UserFriendlyException(L("ChargeIsPaid"));
            }

            charge.VoidedAt = context.Now;
            charge.VoidedByUserId = AbpSession.UserId;
            charge.VoidReason = checkedReason;
            appointment.ExtraCharges -= charge.Amount;
        });
    }

    private async Task ReviewAsync(
        long paymentId, AppointmentPaymentReview to,
        Func<BookingContext, Appointment, AppointmentPayment, Task> review)
    {
        var appointmentId = (await FindPaymentAsync(paymentId)).AppointmentId;

        await ChangeAsync(appointmentId, async (context, appointment) =>
        {
            var payment = await _payments.GetAsync(paymentId);
            if (payment.Status == to)
            {
                return;
            }

            if (payment.Status != AppointmentPaymentReview.Waiting)
            {
                throw new UserFriendlyException(L("ReviewHasChanged"));
            }

            await review(context, appointment, payment);
        });
    }

    private async Task ChangeAsync(long appointmentId, Func<BookingContext, Appointment, Task> change)
    {
        var current = await GetAsync(appointmentId);

        await ExplainAsync(() => _transaction.RunAsync(
            current.DoctorId,
            BookingManager.GetDates(current),
            async context =>
            {
                var appointment = await GetLockedAsync(context, appointmentId);
                await change(context, appointment);
                await UpdateStatusAsync(appointment);

                return true;
            }));
    }

    /// <summary>Two appointments with one reference can be accepted at the same time: the index decides.</summary>
    private async Task ExplainAsync(Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception exception) when (_errors.IsDuplicate(exception, ReferenceIndex))
        {
            throw new UserFriendlyException(L("PaymentReferenceUsed"));
        }
    }

    /// <summary>It may have moved to a date that is not locked since the dates were read.</summary>
    private async Task<Appointment> GetLockedAsync(BookingContext context, long appointmentId)
    {
        var appointment = await _appointments.GetAsync(appointmentId);
        context.RequireLocked(appointment.SessionDate, appointment.StartUtc, appointment.BlockedUntilUtc);

        return appointment;
    }

    private Task<Appointment> GetAsync(long appointmentId)
    {
        return _transaction.ReadAsync(() => _appointments.GetAsync(appointmentId));
    }

    private Task<AppointmentPayment> FindPaymentAsync(long paymentId)
    {
        return _transaction.ReadAsync(() => _payments.GetAsync(paymentId));
    }

    private async Task<List<AppointmentPayment>> GetPaymentsAsync(long appointmentId)
    {
        return await (await _payments.GetAllAsync()).Where(p => p.AppointmentId == appointmentId).ToListAsync();
    }

    /// <summary>What the clinic has of the patient: accepted and not given back.</summary>
    private async Task<decimal> GetHeldAsync(List<AppointmentPayment> payments)
    {
        return GetPaid(payments) - await GetRefundedAsync(payments);
    }

    private static decimal GetPaid(IEnumerable<AppointmentPayment> payments)
    {
        return payments.Where(p => p.Status == AppointmentPaymentReview.Accepted).Sum(p => p.Amount);
    }

    private async Task<decimal> GetRefundedAsync(List<AppointmentPayment> payments)
    {
        var ids = payments.Select(p => p.Id).ToList();

        return await (await _refunds.GetAllAsync()).Where(r => ids.Contains(r.AppointmentPaymentId)).SumAsync(r => r.Amount);
    }

    private async Task RequireRoomAsync(Appointment appointment, decimal amount)
    {
        var left = appointment.TotalPrice - await GetHeldAsync(await GetPaymentsAsync(appointment.Id));
        if (amount > left)
        {
            throw new UserFriendlyException(L("PaymentMoreThanPrice", left));
        }
    }

    private async Task RequireNewReferenceAsync(ClinicPaymentMethod method, string reference, long? paymentId)
    {
        if (reference != null && await (await _payments.GetAllAsync()).AnyAsync(p =>
                p.Method == method && p.ReferenceNumber == reference && p.Id != paymentId &&
                p.Status == AppointmentPaymentReview.Accepted))
        {
            throw new UserFriendlyException(L("PaymentReferenceUsed"));
        }
    }

    private async Task RequireAccountAsync(int? accountId, ClinicPaymentMethod method)
    {
        if (accountId != null && !await (await _accounts.GetAllAsync()).AnyAsync(a => a.Id == accountId && a.Method == method))
        {
            throw new UserFriendlyException(L("PaymentAccountNotFound"));
        }
    }

    private async Task AddReceiptAsync(Appointment appointment, PaidMoney money, string reference, Stream receipt)
    {
        // The money has left. So an account that was paused, filled up or deleted since does not refuse the receipt
        var account = money.AccountId == null ? null : await _accounts.FirstOrDefaultAsync(money.AccountId.Value);
        var method = account?.Method ?? money.Method;

        await RequireRoomAsync(appointment, money.Amount);
        await RequireNewReferenceAsync(method, reference, null);

        receipt.Position = 0; // The work runs again after a deadlock
        var file = await _files.SaveAsync(
            receipt, FileCategory.ClinicReceipt, new StoredFileOwner { TenantId = appointment.TenantId });
        await AddAsync(new AppointmentPayment
        {
            TenantId = appointment.TenantId,
            AppointmentId = appointment.Id,
            Method = method,
            PaymentAccountId = account?.Id,
            Amount = money.Amount,
            ReferenceNumber = reference,
            ReceiptFileId = file.Id,
            SentBy = AppointmentActor.Patient,
            Status = AppointmentPaymentReview.Waiting
        });
        appointment.PaymentStatus = AppointmentPaymentStatus.PendingVerification;
    }

    private async Task<long> AddAsync(AppointmentPayment payment)
    {
        await _payments.InsertAndGetIdAsync(payment);
        await AddLogAsync(payment, null, null);

        return payment.Id;
    }

    private async Task SetStatusAsync(AppointmentPayment payment, AppointmentPaymentReview to, string reason)
    {
        var from = payment.Status;
        payment.Status = to;
        await AddLogAsync(payment, from, reason);
        await CurrentUnitOfWork.SaveChangesAsync(); // The sums are read from the database
    }

    private Task AddLogAsync(AppointmentPayment payment, AppointmentPaymentReview? from, string reason)
    {
        return _log.InsertAsync(new PaymentVerificationLog
        {
            TenantId = payment.TenantId,
            AppointmentPaymentId = payment.Id,
            FromStatus = from,
            ToStatus = payment.Status,
            Reason = reason
        });
    }

    private async Task UpdateStatusAsync(Appointment appointment)
    {
        var payments = await GetPaymentsAsync(appointment.Id);
        var paid = GetPaid(payments);
        var refunded = await GetRefundedAsync(payments);

        appointment.PaymentStatus =
            payments.Any(p => p.Status == AppointmentPaymentReview.Waiting) ? AppointmentPaymentStatus.PendingVerification
            : paid == 0 ? AppointmentPaymentStatus.Unpaid
            : refunded >= paid ? AppointmentPaymentStatus.Refunded
            : refunded > 0 ? AppointmentPaymentStatus.PartiallyRefunded
            : paid < appointment.TotalPrice ? AppointmentPaymentStatus.PartiallyPaid
            : AppointmentPaymentStatus.Paid;
    }

    /// <summary>One that the doctor wants to approve stays as it is.</summary>
    /// <returns>Whether the patient was told that it is confirmed.</returns>
    private async Task<bool> ConfirmIfPaidAsync(BookingContext context, Appointment appointment)
    {
        var row = appointment.Status == AppointmentStatus.ReschedulingPending
            ? await _absences.FindOpenAsync(appointment.Id)
            : null;
        if ((row?.ResumeStatus ?? appointment.Status) != AppointmentStatus.Pending || !appointment.ConfirmWhenPaid ||
            await GetHeldAsync(await GetPaymentsAsync(appointment.Id)) < appointment.DepositDue)
        {
            return false;
        }

        if (row != null)
        {
            // It is confirmed with the time that the patient chooses
            row.ResumeStatus = AppointmentStatus.Confirmed;
            return false;
        }

        var session = await _sessions.FirstOrDefaultAsync(appointment.ScheduleSessionId);
        if (ScheduleSession.GetEndUtc(session, appointment.SessionDate) <= context.Now)
        {
            return false;
        }

        await _appointmentManager.ChangeStatusAsync(appointment, AppointmentStatus.Confirmed, AppointmentActor.Staff);
        if (await _bookings.GetStartAsync(appointment) <= context.Now)
        {
            return false;
        }

        await NotifyAsync(appointment, PatientMessage.Confirmed);

        return true;
    }

    private Task NotifyAsync(Appointment appointment, PatientMessage message)
    {
        return _outbox.EnqueueAsync(PatientNotification.Type, new PatientNotification.Payload(appointment.Id, message));
    }

    private string CheckReason(string reason)
    {
        return string.IsNullOrWhiteSpace(reason) ? throw new UserFriendlyException(L("PaymentReasonRequired")) : reason.Trim();
    }

    /// <returns>The reference as it is saved: null for cash.</returns>
    private string Check(PaidMoney money, bool isTransfer)
    {
        if (!Enum.IsDefined(money.Method) || isTransfer && money.Method == ClinicPaymentMethod.Cash)
        {
            throw new UserFriendlyException(L("ClinicPaymentMethodNotAllowed"));
        }

        if (money.Amount <= 0 || decimal.Round(money.Amount, 2) != money.Amount)
        {
            throw new UserFriendlyException(L("ClinicPaymentAmountInvalid"));
        }

        if (money.Method == ClinicPaymentMethod.Cash)
        {
            return null;
        }

        // The same transfer must look the same, however it is typed
        var reference = AsciiDigits.From(string.Concat((money.Reference ?? "").Where(c => !char.IsWhiteSpace(c))))
            .ToUpperInvariant();
        if (string.IsNullOrEmpty(reference) || reference.Length > AppointmentPayment.MaxReferenceNumberLength)
        {
            throw new UserFriendlyException(L("PaymentReferenceRequired"));
        }

        return reference;
    }
}

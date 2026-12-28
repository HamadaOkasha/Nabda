using Abp.Application.Services;
using Abp.Auditing;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.Runtime.Session;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Bookings;
using Nabda.Branches;
using Nabda.Data;
using Nabda.Doctors;
using Nabda.Otp;
using Nabda.Patients;
using Nabda.Payments;
using Nabda.PublicPages.Dto;
using Nabda.PublicPages.Guests;
using Nabda.Scheduling;
using Nabda.Services;
using Nabda.Services.Dto;
using Nabda.Validation;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.PublicPages;

/// <summary>For the Razor pages only: it is not an API. Like <see cref="GuestBookingAppService"/> it has no unit of work.</summary>
[RemoteService(false)]
[AbpAllowAnonymous]
[DisableAuditing]
[UnitOfWork(IsDisabled = true)]
public class GuestAppointmentAppService : NabdaAppServiceBase, IGuestAppointmentAppService
{
    private readonly PhoneBookings _phoneBookings;
    private readonly GuestTimes _times;
    private readonly GuestCodes _codes;
    private readonly OtpManager _otp;
    private readonly BookingManager _bookings;
    private readonly BookingTransaction _transaction;
    private readonly PublicDoctorFinder _finder;
    private readonly BookingEligibility _eligibility;
    private readonly AppointmentPaymentManager _payments;
    private readonly GuestPayments _guestPayments;
    private readonly IRepository<AppointmentPayment, long> _paid;
    private readonly IRepository<PaymentRefund, long> _refunds;
    private readonly IRepository<Appointment, long> _appointments;
    private readonly IRepository<TenantPatient, long> _tenantPatients;
    private readonly IRepository<Doctor> _doctors;
    private readonly IRepository<Branch> _branches;
    private readonly IRepository<ScheduleSession> _sessions;

    public GuestAppointmentAppService(
        PhoneBookings phoneBookings,
        GuestTimes times,
        GuestCodes codes,
        OtpManager otp,
        BookingManager bookings,
        BookingTransaction transaction,
        PublicDoctorFinder finder,
        BookingEligibility eligibility,
        AppointmentPaymentManager payments,
        GuestPayments guestPayments,
        IRepository<AppointmentPayment, long> paid,
        IRepository<PaymentRefund, long> refunds,
        IRepository<Appointment, long> appointments,
        IRepository<TenantPatient, long> tenantPatients,
        IRepository<Doctor> doctors,
        IRepository<Branch> branches,
        IRepository<ScheduleSession> sessions)
    {
        _phoneBookings = phoneBookings;
        _times = times;
        _codes = codes;
        _otp = otp;
        _bookings = bookings;
        _transaction = transaction;
        _finder = finder;
        _eligibility = eligibility;
        _payments = payments;
        _guestPayments = guestPayments;
        _paid = paid;
        _refunds = refunds;
        _appointments = appointments;
        _tenantPatients = tenantPatients;
        _doctors = doctors;
        _branches = branches;
        _sessions = sessions;
    }

    public async Task<GuestCodeDto> SendCodeAsync(string number, string phone, Guid formKey, bool again = false)
    {
        var found = await RequireAsync(number, phone);
        PhoneNumbers.TryNormalize(phone, out var normalized);
        var operation = GuestCodes.OperationOf(number.Trim().ToUpperInvariant(), formKey);

        return again
            ? await _codes.SendAgainAsync(normalized, OtpPurpose.BookingAccess, operation, found.TenantId)
            : await _codes.SendAsync(normalized, OtpPurpose.BookingAccess, operation, found.TenantId);
    }

    public async Task<GuestCodeDto> SendBySmsAsync(Guid reference, string phone)
    {
        return await _codes.SendBySmsAsync(reference, phone, OtpPurpose.BookingAccess, null);
    }

    public async Task<bool> VerifyAsync(Guid reference, string phone, string code)
    {
        return await _otp.VerifyAsync(reference, phone, OtpPurpose.BookingAccess, code) != null;
    }

    public async Task<GuestAppointmentDto> FindAsync(string number, string phone)
    {
        var found = await LookUpAsync(number, phone);
        if (found == null)
        {
            return null;
        }

        using (AbpSession.Use(found.Value.TenantId, null))
        {
            var appointment = await _transaction.ReadAsync(() => ReadAsync(found.Value.Id));
            if (await _transaction.ReadAsync(async () =>
                await _payments.CanSendReceiptAsync(await _appointments.GetAsync(found.Value.Id))))
            {
                appointment.PaymentAccounts = await _guestPayments.GetAccountsAsync();
            }

            return appointment;
        }
    }

    public async Task SendReceiptAsync(string number, string phone, GuestReceiptDto receipt)
    {
        var found = await RequireAsync(number, phone);
        using (AbpSession.Use(found.TenantId, null))
        {
            await _payments.SendReceiptAsync(
                found.Id, new PaidMoney(receipt.Method, receipt.Amount, receipt.ReferenceNumber), receipt.File);
        }
    }

    public async Task CancelAsync(string number, string phone)
    {
        var found = await RequireAsync(number, phone);
        using (AbpSession.Use(found.TenantId, null))
        {
            await _bookings.CancelByPatientAsync(found.Id);
        }
    }

    public async Task<PublicTimesDto> GetNewTimesAsync(string number, string phone, DateOnly? from)
    {
        var found = await RequireAsync(number, phone);
        using (AbpSession.Use(found.TenantId, null))
        {
            var (appointment, canMove) = await _transaction.ReadAsync(async () =>
            {
                var current = await _appointments.GetAsync(found.Id);
                return (current, await CanMoveAsync(current));
            });
            if (!canMove)
            {
                return null;
            }

            var times = await _times.GetAsync(
                appointment.DoctorId, appointment.BranchId, appointment.ServiceId, from, appointment.Id);
            var current = new SlotCode(
                appointment.ScheduleSessionId, appointment.SessionDate, appointment.StartUtc).ToString();
            times.Slots.RemoveAll(s => s.Code == current);

            return times;
        }
    }

    public async Task MoveAsync(string number, string phone, Guid key, string slot)
    {
        var found = await RequireAsync(number, phone);
        var code = SlotCode.Parse(slot) ?? throw new UserFriendlyException(L("BookingNotAvailable"));
        using (AbpSession.Use(found.TenantId, null))
        {
            await _bookings.RescheduleByPatientAsync(
                key, found.Id, code.ScheduleSessionId, code.SessionDate, code.StartUtc);
        }
    }

    private async Task<(int TenantId, long Id)> RequireAsync(string number, string phone)
    {
        return await LookUpAsync(number, phone) ?? throw new UserFriendlyException(L("PublicAppointmentNotFound"));
    }

    private async Task<(int TenantId, long Id)?> LookUpAsync(string number, string phone)
    {
        var found = PhoneNumbers.TryNormalize(phone, out var normalized)
            ? await _phoneBookings.FindAsync(number, normalized)
            : null;

        return found == null ? null : (found.Value.TenantId, found.Value.Id);
    }

    private async Task<GuestAppointmentDto> ReadAsync(long id)
    {
        var appointment = await _appointments.GetAsync(id);
        var patient = await _tenantPatients.GetAsync(appointment.TenantPatientId);
        var doctor = await _doctors.GetAsync(appointment.DoctorId);
        var payments = await _paid.GetAll().AsNoTracking()
            .Where(p => p.AppointmentId == id).OrderBy(p => p.Id).ToListAsync();
        var paymentIds = payments.Select(p => p.Id).ToList();
        // Also a branch or session that is gone by now
        using (CurrentUnitOfWork.DisableFilter(AbpDataFilters.SoftDelete))
        {
            var branch = await _branches.GetAll().AsNoTracking().SingleAsync(b => b.Id == appointment.BranchId);
            var session = await _sessions.GetAll().AsNoTracking().SingleAsync(s => s.Id == appointment.ScheduleSessionId);

            return new GuestAppointmentDto
            {
                Number = appointment.Number,
                Status = appointment.Status,
                PatientName = patient.FullName,
                DoctorName = doctor.FullName,
                DoctorSlug = await _finder.HasPageAsync(doctor.Id) ? doctor.Slug : null,
                BranchName = branch.Name,
                Address = branch.Address,
                BranchPhone = branch.Phone,
                ServiceName = appointment.ServiceName,
                Requirements = ProcedureRequirementDto.Of(BookedProcedure.Parse(appointment.Requirements)?.Details),
                Price = appointment.Price,
                DepositDue = appointment.DepositDue,
                KeepDeposit = appointment.KeepDeposit,
                Payments = payments.Select(p => new GuestPaymentDto
                {
                    Status = p.Status,
                    Amount = p.Amount,
                    RejectReason = p.RejectReason
                }).ToList(),
                Refunded = await _refunds.GetAll()
                    .Where(r => paymentIds.Contains(r.AppointmentPaymentId)).SumAsync(r => r.Amount),
                OwesRefund = await _appointments.GetAll().Where(Appointment.OwesRefund).AnyAsync(a => a.Id == id),
                Date = appointment.LocalDate,
                Time = appointment.StartTime,
                SessionStart = session.StartTime,
                CancellationDeadlineHours = appointment.CancellationDeadlineHours,
                CanCancel = await IsBeforeDeadlineAsync(appointment),
                CanMove = await CanMoveAsync(appointment)
            };
        }
    }

    private async Task<bool> IsBeforeDeadlineAsync(Appointment appointment)
    {
        return appointment.IsBeforeDeadline(await _bookings.GetStartAsync(appointment), Clock.Now);
    }

    /// <summary>No time is given online while the clinic takes no online bookings, so none is offered.</summary>
    private async Task<bool> CanMoveAsync(Appointment appointment)
    {
        return appointment.RescheduleCount < Appointment.MaxPatientReschedules &&
               appointment.Status != AppointmentStatus.ReschedulingPending && await IsBeforeDeadlineAsync(appointment) &&
               await _eligibility.GetReasonAsync(appointment.DoctorId, SlotChannel.Online, Clock.Now) == null;
    }
}

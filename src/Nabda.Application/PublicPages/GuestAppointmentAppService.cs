using Abp.Application.Services;
using Abp.Auditing;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.Runtime.Session;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Absences;
using Nabda.Bookings;
using Nabda.Branches;
using Nabda.Data;
using Nabda.Doctors;
using Nabda.FollowUps;
using Nabda.Otp;
using Nabda.Patients;
using Nabda.Payments;
using Nabda.PublicPages.Dto;
using Nabda.PublicPages.Guests;
using Nabda.Scheduling;
using Nabda.Services;
using Nabda.Services.Dto;
using Nabda.Timing;
using Nabda.Validation;
using System;
using System.Collections.Generic;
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
    private const int MaxSuggestions = 3;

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
    private readonly FollowUpManager _followUps;
    private readonly AbsenceRecords _absences;
    private readonly IRepository<ServiceBranch> _serviceBranches;
    private readonly IRepository<Service> _services;
    private readonly ServiceDeposit _deposit;
    private readonly IRepository<DoctorSettings> _settings;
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
        FollowUpManager followUps,
        AbsenceRecords absences,
        IRepository<ServiceBranch> serviceBranches,
        IRepository<Service> services,
        ServiceDeposit deposit,
        IRepository<DoctorSettings> settings,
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
        _followUps = followUps;
        _absences = absences;
        _serviceBranches = serviceBranches;
        _services = services;
        _deposit = deposit;
        _settings = settings;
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
                appointment.DoctorId, appointment.BranchId, appointment.ServiceId, from, appointment.Id,
                appointment.OriginalAppointmentId);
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

    public async Task<GuestAwayDto> FindAwayAsync(string number, string phone, int? branchId, DateOnly? from)
    {
        var found = await RequireAsync(number, phone);
        using (AbpSession.Use(found.TenantId, null))
        {
            var (appointment, absenceEnd) = await _transaction.ReadAsync(async () =>
                (await _appointments.GetAsync(found.Id), await _absences.FindOpenEndAsync(found.Id)));
            if (absenceEnd == null)
            {
                return null;
            }

            var result = new GuestAwayDto { Branches = await _transaction.ReadAsync(() => GetBranchesAsync(appointment)) };
            if (result.Branches.Count == 0)
            {
                return result;
            }

            var back = EgyptTime.Today(absenceEnd.Value);
            var wanted = result.Branches.Find(b => b.Id == (branchId ?? appointment.BranchId)) ?? result.Branches[0];
            result.BranchId = wanted.Id;
            result.Times = await GetTimesAsync(appointment, wanted.Id, from, back);
            if (from != null)
            {
                return result; // They look further themselves
            }

            foreach (var branch in result.Branches)
            {
                var times = branch == wanted ? result.Times : await GetTimesAsync(appointment, branch.Id, null, back);
                result.Suggestions.AddRange(
                    times.Slots.Take(MaxSuggestions).Select(s => new GuestSuggestionDto { Branch = branch, Slot = s }));
            }

            result.Suggestions = result.Suggestions
                .OrderBy(s => s.Slot.Date).ThenBy(s => s.Slot.Time ?? s.Slot.SessionStart).Take(MaxSuggestions).ToList();
            await _transaction.ReadAsync(async () =>
            {
                await _absences.AddOffersAsync(found.Id, result.Suggestions.ConvertAll(ToOffer));
                return true;
            });

            return result;
        }
    }

    public async Task ChooseAsync(string number, string phone, Guid key, int branchId, string slot)
    {
        var found = await RequireAsync(number, phone);
        var code = SlotCode.Parse(slot) ?? throw new UserFriendlyException(L("BookingNotAvailable"));
        using (AbpSession.Use(found.TenantId, null))
        {
            await _bookings.ChooseAfterAbsenceAsync(
                key, found.Id, branchId, code.ScheduleSessionId, code.SessionDate, code.StartUtc);
        }
    }

    public async Task DeclineAsync(string number, string phone)
    {
        var found = await RequireAsync(number, phone);
        using (AbpSession.Use(found.TenantId, null))
        {
            await _bookings.DeclineAfterAbsenceAsync(found.Id);
        }
    }

    /// <summary>In a long absence the first months have no times, so the list then starts when the doctor is back.</summary>
    private async Task<PublicTimesDto> GetTimesAsync(Appointment appointment, int branchId, DateOnly? from, DateOnly back)
    {
        var times = await _times.GetAsync(
            appointment.DoctorId, branchId, appointment.ServiceId, from, appointment.Id, appointment.OriginalAppointmentId);

        return times.Slots.Count > 0 || from != null
            ? times
            : await _times.GetAsync(
                appointment.DoctorId, branchId, appointment.ServiceId, back, appointment.Id, appointment.OriginalAppointmentId);
    }

    /// <summary>Where the service of the appointment is given now. None while the clinic can take no bookings at all.</summary>
    private async Task<List<GuestBranchDto>> GetBranchesAsync(Appointment appointment)
    {
        // Also of a doctor who has paused online booking: this patient has a booking already
        if (await _eligibility.GetReasonAsync(appointment.DoctorId, SlotChannel.Clinic, Clock.Now) != null)
        {
            return new List<GuestBranchDto>();
        }

        var ids = appointment.OriginalAppointmentId == null
            ? await _serviceBranches.GetAll().Where(l => l.ServiceId == appointment.ServiceId).Select(l => l.BranchId).ToListAsync()
            : (await _followUps.FindTermsAsync(appointment.OriginalAppointmentId.Value))?.BranchIds.ToList() ?? new List<int>();
        if (await _services.CountAsync(s => s.Id == appointment.ServiceId) == 0)
        {
            return new List<GuestBranchDto>();
        }

        return await _branches.GetAll()
            .Where(b => ids.Contains(b.Id) && b.IsActive && b.IsPublished).OrderBy(b => b.Id)
            .Select(b => new GuestBranchDto { Id = b.Id, Name = b.Name, Address = b.Address }).ToListAsync();
    }

    private static EmergencyRescheduleOffer ToOffer(GuestSuggestionDto suggestion)
    {
        var code = SlotCode.Parse(suggestion.Slot.Code);

        return new EmergencyRescheduleOffer
        {
            BranchId = suggestion.Branch.Id,
            ScheduleSessionId = code.ScheduleSessionId,
            SessionDate = code.SessionDate,
            Date = suggestion.Slot.Date,
            StartTime = suggestion.Slot.Time
        };
    }

    public async Task<GuestFollowUpDto> FindFollowUpAsync(string number, string phone, int? branchId, DateOnly? from)
    {
        var found = await RequireAsync(number, phone);
        using (AbpSession.Use(found.TenantId, null))
        {
            var (followUp, original) = await _transaction.ReadAsync(async () =>
            {
                var appointment = await _appointments.GetAsync(found.Id);
                return (await FindFollowUpAsync(appointment, branchId), appointment);
            });
            if (followUp != null)
            {
                followUp.Times = await _times.GetAsync(
                    original.DoctorId, followUp.BranchId, original.ServiceId, from, originalAppointmentId: original.Id);
            }

            return followUp;
        }
    }

    public async Task<string> BookFollowUpAsync(
        string number, string phone, Guid key, int branchId, string slot, string language)
    {
        var found = await RequireAsync(number, phone);
        var code = SlotCode.Parse(slot) ?? throw new UserFriendlyException(L("BookingNotAvailable"));
        using (AbpSession.Use(found.TenantId, null))
        {
            var original = await _transaction.ReadAsync(() => _appointments.GetAsync(found.Id));

            return await _bookings.BookFollowUpByPatientAsync(key, new SlotChoice(
                original.DoctorId, branchId, original.ServiceId, code.ScheduleSessionId, code.SessionDate, code.StartUtc,
                original.Id), language);
        }
    }

    private async Task<GuestFollowUpDto> FindFollowUpAsync(Appointment original, int? branchId)
    {
        var status = await _followUps.FindAsync(original.Id);
        if (status?.CanBook(EgyptTime.Today(Clock.Now)) != true || !status.Terms.OnlineBookingEnabled ||
            await _eligibility.GetReasonAsync(original.DoctorId, SlotChannel.Online, Clock.Now) != null)
        {
            return null;
        }

        var branches = await _branches.GetAll()
            .Where(b => status.Terms.BranchIds.Contains(b.Id) && b.IsActive && b.IsPublished).OrderBy(b => b.Id)
            .Select(b => new GuestBranchDto { Id = b.Id, Name = b.Name, Address = b.Address }).ToListAsync();
        if (branches.Count == 0)
        {
            return null;
        }

        var wanted = branchId ?? original.BranchId;
        var terms = new Service();
        status.Terms.ApplyTo(terms);
        var settings = await _settings.FirstOrDefaultAsync(s => true) ?? new DoctorSettings();
        var depositDue = await _deposit.GetAsync(terms);

        return new GuestFollowUpDto
        {
            Price = terms.Price,
            DepositDue = depositDue,
            KeepDeposit = depositDue > 0 && settings.KeepDepositAfterDeadline,
            CancellationDeadlineHours = settings.CancellationDeadlineHours,
            ValidUntil = status.Terms.ValidUntil,
            Branches = branches,
            BranchId = (branches.Find(b => b.Id == wanted) ?? branches[0]).Id
        };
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
        var followUp = appointment.Status == AppointmentStatus.Completed ? await FindFollowUpAsync(appointment, null) : null;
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
                IsDoctorAway = await _absences.FindOpenAsync(id) != null,
                CanCancel = appointment.Status != AppointmentStatus.ReschedulingPending && await IsBeforeDeadlineAsync(appointment),
                CanMove = await CanMoveAsync(appointment),
                FollowUpUntil = followUp?.ValidUntil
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

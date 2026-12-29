using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Absences;
using Nabda.Authorization.Login;
using Nabda.FollowUps;
using Nabda.Otp;
using Nabda.Notifications;
using Nabda.Outbox;
using Nabda.Patients;
using Nabda.Payments;
using Nabda.Queue;
using Nabda.Scheduling;
using Nabda.Services;
using Nabda.Timing;
using Nabda.Validation;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace Nabda.Bookings;

/// <summary>A place, as chosen from the list of free times.</summary>
/// <param name="StartUtc">Null for a session that is booked without times, and for a walk-in.</param>
/// <param name="OriginalAppointmentId">For a follow-up: the visit it belongs to.</param>
public record SlotChoice(
    int DoctorId, int BranchId, int ServiceId, int ScheduleSessionId, DateOnly SessionDate, DateTime? StartUtc,
    long? OriginalAppointmentId = null);

/// <summary>A time that is kept for a patient. Whoever has the token may confirm or release it.</summary>
/// <param name="IsLive">False if a repeated request asked for a time that was given back or booked since.</param>
public record HeldSlot(
    Guid PublicId, string Token, DateTime ExpiresAt, DateOnly Date, TimeOnly? StartTime, decimal Price,
    decimal DepositDue, bool IsLive = true);

/// <summary>
/// Books a time of the current clinic, for a patient online or for its staff. Call it outside a unit of work:
/// <see cref="BookingTransaction"/> opens its own.
/// </summary>
public class BookingManager : DomainService
{
    private static readonly SlotUnavailableReason[] TakenReasons =
    {
        SlotUnavailableReason.Busy, SlotUnavailableReason.Full, SlotUnavailableReason.Reserved
    };

    private readonly BookingTransaction _transaction;
    private readonly AvailabilityManager _availability;
    private readonly BookingEligibility _eligibility;
    private readonly AppointmentManager _appointmentManager;
    private readonly AppointmentHoldManager _holdManager;
    private readonly HoldTokens _tokens;
    private readonly PhoneBookings _phoneBookings;
    private readonly PatientManager _patients;
    private readonly OtpManager _otp;
    private readonly IOutbox _outbox;
    private readonly ServiceDeposit _deposit;
    private readonly IRepository<Appointment, long> _appointments;
    private readonly IRepository<TenantPatient, long> _tenantPatients;
    private readonly IRepository<Patient, long> _people;
    private readonly IRepository<ScheduleSession> _sessions;
    private readonly IRepository<AppointmentHold, long> _holds;
    private readonly IRepository<QueueEntry, long> _queue;
    private readonly ProcedureRules _procedures;
    private readonly FollowUpManager _followUps;
    private readonly AbsenceRecords _absences;

    public BookingManager(
        BookingTransaction transaction,
        AvailabilityManager availability,
        BookingEligibility eligibility,
        AppointmentManager appointmentManager,
        AppointmentHoldManager holdManager,
        HoldTokens tokens,
        PhoneBookings phoneBookings,
        PatientManager patients,
        OtpManager otp,
        IOutbox outbox,
        ServiceDeposit deposit,
        IRepository<Appointment, long> appointments,
        IRepository<TenantPatient, long> tenantPatients,
        IRepository<Patient, long> people,
        IRepository<ScheduleSession> sessions,
        IRepository<AppointmentHold, long> holds,
        IRepository<QueueEntry, long> queue,
        ProcedureRules procedures,
        FollowUpManager followUps,
        AbsenceRecords absences)
    {
        _transaction = transaction;
        _availability = availability;
        _eligibility = eligibility;
        _appointmentManager = appointmentManager;
        _holdManager = holdManager;
        _tokens = tokens;
        _phoneBookings = phoneBookings;
        _patients = patients;
        _otp = otp;
        _outbox = outbox;
        _deposit = deposit;
        _appointments = appointments;
        _tenantPatients = tenantPatients;
        _people = people;
        _sessions = sessions;
        _holds = holds;
        _queue = queue;
        _procedures = procedures;
        _followUps = followUps;
        _absences = absences;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <summary>Keeps a time for <see cref="AppointmentHold.Lifetime"/> while the patient confirms their phone.</summary>
    /// <param name="key">Chosen by the client for this request. Sent again, it gets the same hold.</param>
    /// <param name="answers">What a procedure asks. Checked here, and not again when the hold is confirmed.</param>
    public async Task<HeldSlot> HoldAsync(Guid key, SlotChoice choice, string phone, PatientAnswers answers = null)
    {
        if (!PhoneNumbers.TryNormalize(phone, out var normalizedPhone))
        {
            throw new UserFriendlyException(L("InvalidPhoneNumber"));
        }

        var publicId = await _transaction.RunOnceAsync(
            new IdempotentRequest("Hold", key, new { choice, normalizedPhone, answers }),
            choice.DoctorId,
            await GetDatesAsync(choice),
            async context =>
            {
                var (slot, availability) = await RequireAsync(context, choice, SlotChannel.Online);
                var hold = new AppointmentHold { Phone = normalizedPhone, Price = availability.Service.Price };
                hold.DepositDue = await _deposit.GetAsync(availability.Service);
                hold.CancellationDeadlineHours = availability.Request.Settings.CancellationDeadlineHours;
                hold.KeepDeposit = hold.DepositDue > 0 && availability.Request.Settings.KeepDepositAfterDeadline;
                hold.Requirements = await _procedures.CheckAsync(availability.Service, answers);
                Fill(hold, choice, slot);
                await _phoneBookings.CheckNewHoldAsync(context, normalizedPhone);
                await _holdManager.CreateAsync(context, hold);

                return hold.PublicId.ToString();
            },
            () => LooksTakenAsync(choice, SlotChannel.Online));

        var saved = await _transaction.ReadAsync(() => FindHoldAsync(Guid.Parse(publicId)));

        return new HeldSlot(
            saved.PublicId, _tokens.Create(saved.PublicId), saved.ExpiresAt, saved.LocalDate, saved.StartTime, saved.Price,
            saved.DepositDue, saved.IsLive(Clock.Now));
    }

    /// <summary>
    /// The phone is proven, and the patient now has <see cref="AppointmentHold.ExtendedLifetime"/> to transfer the deposit
    /// and send the receipt. Doing it again changes nothing. The limits of the phone are checked here, before any money is
    /// sent.
    /// </summary>
    /// <param name="proof">As in <see cref="ConfirmHoldAsync"/>.</param>
    /// <returns>Until when the time is kept.</returns>
    public async Task<DateTime> StartPaymentAsync(Guid publicId, string token, string proof)
    {
        var held = await GetHoldAsync(publicId, token);

        await _transaction.RunAsync(held.DoctorId, GetDates(held), async context =>
        {
            var hold = await FindHoldAsync(publicId);
            if (!hold.IsLive(context.Now))
            {
                throw context.Refuse(BookingRefusal.HoldExpired);
            }

            if (hold.ExtendedAt != null)
            {
                return false;
            }

            if (await _otp.ConsumeAsync(proof, OtpPurpose.Booking) != hold.Phone)
            {
                throw context.Refuse(BookingRefusal.PhoneNotVerified);
            }

            await _phoneBookings.CheckIsNotDoctorAsync(context, hold.Phone);
            await _phoneBookings.CheckNewBookingAsync(context, hold.Phone, hold.LocalDate);
            // Nobody should send money for a time that was taken away since
            await RequireAsync(context, ToChoice(hold), SlotChannel.Online, hold.Id);

            return await _holdManager.TryExtendForReceiptAsync(context, hold.Id);
        });

        return (await _transaction.ReadAsync(() => FindHoldAsync(publicId))).ExpiresAt;
    }

    /// <returns>Until when a receipt can be sent for the hold, or null if none is awaited.</returns>
    public async Task<DateTime?> FindPaymentDeadlineAsync(Guid publicId, string token)
    {
        var hold = await GetHoldAsync(publicId, token);

        return hold.ExtendedAt != null && hold.IsLive(Clock.Now) ? hold.ExpiresAt : null;
    }

    /// <summary>
    /// Turns a live hold into an appointment, at the price that was shown. It waits for the clinic's approval unless the
    /// clinic confirms by itself, the service allows it and the patient came to earlier ones. A hold with a deposit is
    /// refused: see <see cref="AppointmentPaymentManager.BookAsync"/>.
    /// </summary>
    /// <param name="proof">From <see cref="OtpManager.VerifyAsync"/>, for the phone of the hold.</param>
    /// <returns>The number of the appointment.</returns>
    public Task<string> ConfirmHoldAsync(Guid key, Guid publicId, string token, string proof, PatientDetails patient)
    {
        return ConfirmHoldAsync(key, publicId, token, patient, async (context, hold) =>
        {
            if (hold.DepositDue > 0)
            {
                throw context.Refuse(BookingRefusal.NotAvailable);
            }

            if (await _otp.ConsumeAsync(proof, OtpPurpose.Booking) != hold.Phone)
            {
                throw context.Refuse(BookingRefusal.PhoneNotVerified);
            }

            await _phoneBookings.CheckIsNotDoctorAsync(context, hold.Phone);
            await _phoneBookings.CheckNewBookingAsync(context, hold.Phone, hold.LocalDate);
        }, null);
    }

    /// <param name="pay">Saves the receipt of the new appointment, in the same transaction.</param>
    internal Task<string> ConfirmPaidHoldAsync(
        Guid key, Guid publicId, string token, PatientDetails patient, Func<Appointment, Task> pay)
    {
        return ConfirmHoldAsync(key, publicId, token, patient, (context, hold) => hold.ExtendedAt == null
            ? throw context.Refuse(BookingRefusal.PhoneNotVerified)
            : Task.CompletedTask, pay);
    }

    private async Task<string> ConfirmHoldAsync(
        Guid key, Guid publicId, string token, PatientDetails patient, Func<BookingContext, AppointmentHold, Task> check,
        Func<Appointment, Task> pay)
    {
        var held = await GetHoldAsync(publicId, token);

        return await _transaction.RunOnceAsync(
            new IdempotentRequest("ConfirmHold", key, new { publicId }),
            held.DoctorId,
            GetDates(held),
            async context =>
            {
                var hold = await FindHoldAsync(publicId);
                if (!hold.IsLive(context.Now))
                {
                    throw context.Refuse(BookingRefusal.HoldExpired);
                }

                await check(context, hold);
                var (_, availability) = await RequireAsync(
                    context, ToChoice(hold), SlotChannel.Online, hold.Id, ignoresAbsences: pay != null);

                var needsNoDoctor = availability.Request.Settings.AutoConfirm && !availability.Service.NeedsApproval;
                var confirms = needsNoDoctor && pay == null &&
                    !await _phoneBookings.NeedsApprovalAsync(context, hold.Phone);
                var appointment = NewAppointment(availability, AppointmentSource.Online,
                    confirms ? AppointmentStatus.Confirmed : AppointmentStatus.Pending);
                appointment.ConfirmWhenPaid = needsNoDoctor && pay != null;
                appointment.Language = patient.Language;
                appointment.TenantPatientId =
                    await _patients.RegisterAsync(context, hold.Phone, patient, ConsentChannel.Code);
                if (hold.StartUtc != null)
                {
                    // The held time stays, also if the service has become longer or shorter since
                    appointment.DurationMinutes = (int)(hold.EndUtc.Value - hold.StartUtc.Value).TotalMinutes;
                    appointment.BufferMinutes = (int)(hold.BlockedUntilUtc.Value - hold.EndUtc.Value).TotalMinutes;
                }

                if (!await _holdManager.TryConvertAsync(context, hold.Id, appointment, AppointmentActor.Patient))
                {
                    throw context.Refuse(BookingRefusal.HoldExpired);
                }

                if (pay != null)
                {
                    await pay(appointment);
                }

                var absenceId = pay == null ? null : await _absences.FindCoveringAsync(appointment);
                await TellStaffAsync(appointment, pay == null ? Notices.NewBooking : Notices.NewPaidBooking);
                if (absenceId != null)
                {
                    // The money may be on its way, so the booking counts, and its patient chooses like the others
                    await _absences.AttachAsync(absenceId.Value, appointment, AppointmentActor.System);

                    return appointment.Number;
                }

                await NotifyAsync(appointment, confirms ? PatientMessage.Confirmed : PatientMessage.Received);

                return appointment.Number;
            });
    }

    /// <summary>For a confirmation that was sent twice.</summary>
    /// <returns>The number of the appointment that the hold became, or null.</returns>
    public async Task<string> FindConfirmedAsync(Guid publicId, string token)
    {
        var held = await GetHoldAsync(publicId, token);

        return held.AppointmentId == null
            ? null
            : (await _transaction.ReadAsync(() => _appointments.GetAsync(held.AppointmentId.Value))).Number;
    }

    /// <returns>The ID of the hold, or null if the token is not its own or it belongs to another clinic.</returns>
    public async Task<long?> FindHoldIdAsync(Guid publicId, string token)
    {
        try
        {
            return (await GetHoldAsync(publicId, token)).Id;
        }
        catch (EntityNotFoundException)
        {
            return null;
        }
    }

    /// <summary>Gives the time back. Doing it again changes nothing.</summary>
    public async Task ReleaseHoldAsync(Guid publicId, string token)
    {
        var held = await GetHoldAsync(publicId, token);

        await _transaction.RunAsync(held.DoctorId, GetDates(held),
            context => _holdManager.TryReleaseAsync(context, held.Id));
    }

    /// <summary>
    /// Books for a patient who called or came. The caller has checked the permission and has the patient's consent.
    /// </summary>
    /// <param name="isWalkIn">In the clinic now: no time, and only in a session of today.</param>
    /// <returns>The number of the appointment.</returns>
    public async Task<string> BookByClinicAsync(
        Guid key, SlotChoice choice, bool isWalkIn, string phone, PatientDetails patient, ConsentChannel consent)
    {
        if (!PhoneNumbers.TryNormalize(phone, out var normalizedPhone))
        {
            throw new UserFriendlyException(L("InvalidPhoneNumber"));
        }

        if (isWalkIn && choice.StartUtc != null)
        {
            throw new ArgumentException("A walk-in has no time.", nameof(choice));
        }

        return await _transaction.RunOnceAsync(
            new IdempotentRequest("ClinicBooking", key, new { choice, isWalkIn, normalizedPhone, patient }),
            choice.DoctorId,
            await GetDatesAsync(choice),
            async context =>
            {
                await _phoneBookings.CheckIsNotDoctorAsync(context, normalizedPhone);
                var (slot, availability) = await RequireAsync(context, choice, SlotChannel.Clinic);
                CheckWithoutTime(context, choice, isWalkIn, availability);

                var appointment = NewAppointment(availability,
                    isWalkIn ? AppointmentSource.WalkIn : AppointmentSource.Reception, AppointmentStatus.Confirmed);
                appointment.Price = availability.Service.Price;
                appointment.Requirements = await _procedures.CheckAsync(availability.Service, patient.Answers);
                appointment.Language = patient.Language;
                appointment.TenantPatientId = await _patients.RegisterAsync(context, normalizedPhone, patient, consent);
                Fill(appointment, choice, slot);
                await _appointmentManager.CreateAsync(context, appointment, AppointmentActor.Staff);
                if (!isWalkIn)
                {
                    await NotifyAsync(appointment, PatientMessage.Confirmed);
                }

                return appointment.Number;
            },
            () => LooksTakenAsync(choice, SlotChannel.Clinic));
    }

    /// <summary>
    /// Books a follow-up of a completed visit for its patient, with the terms that the visit gave. Nothing new is asked:
    /// name, phone and consent are those of the visit. The caller has checked the permission.
    /// </summary>
    /// <param name="choice">With the visit it belongs to.</param>
    /// <param name="isWalkIn">As in <see cref="BookByClinicAsync"/>.</param>
    /// <returns>The number of the appointment.</returns>
    public Task<string> BookFollowUpByClinicAsync(Guid key, SlotChoice choice, bool isWalkIn)
    {
        if (isWalkIn && choice.StartUtc != null)
        {
            throw new ArgumentException("A walk-in has no time.", nameof(choice));
        }

        return BookFollowUpAsync(key, choice, SlotChannel.Clinic, isWalkIn, null);
    }

    /// <summary>
    /// The patient came, although their appointment was cancelled or moved while the reception was offline: they are seen
    /// without a time. The other appointment stays as it is.
    /// </summary>
    /// <param name="sessionId">The session they came to.</param>
    /// <returns>The number of the new appointment.</returns>
    public async Task<string> AdmitAsync(Guid key, long appointmentId, int branchId, int sessionId, DateOnly date)
    {
        var original = await _transaction.ReadAsync(() => _appointments.GetAsync(appointmentId));
        var choice = new SlotChoice(original.DoctorId, branchId, original.ServiceId, sessionId, date, null);
        if (original.Type == AppointmentType.FollowUp)
        {
            return await BookFollowUpByClinicAsync(
                key, choice with { OriginalAppointmentId = original.OriginalAppointmentId }, true);
        }

        return await _transaction.RunOnceAsync(
            new IdempotentRequest("Admit", key, new { appointmentId, choice }),
            choice.DoctorId,
            await GetDatesAsync(choice),
            async context =>
            {
                var (slot, availability) = await RequireAsync(context, choice, SlotChannel.Clinic);
                CheckWithoutTime(context, choice, true, availability);
                var appointment = NewAppointment(availability, AppointmentSource.WalkIn, AppointmentStatus.Confirmed);
                appointment.Price = availability.Service.Price;
                appointment.Requirements = original.Requirements;
                appointment.Language = original.Language;
                appointment.TenantPatientId = original.TenantPatientId;
                Fill(appointment, choice, slot);
                await _appointmentManager.CreateAsync(context, appointment, AppointmentActor.Staff);

                return appointment.Number;
            });
    }

    /// <summary>
    /// The same by the patient, who has proven their phone. It waits for the clinic for the same reasons as another
    /// online booking, or for its deposit.
    /// </summary>
    public Task<string> BookFollowUpByPatientAsync(Guid key, SlotChoice choice, string language)
    {
        return BookFollowUpAsync(key, choice, SlotChannel.Online, false, language);
    }

    private async Task<string> BookFollowUpAsync(
        Guid key, SlotChoice choice, SlotChannel channel, bool isWalkIn, string language)
    {
        var originalId = choice.OriginalAppointmentId
            ?? throw new ArgumentException("A follow-up belongs to a visit.", nameof(choice));

        return await _transaction.RunOnceAsync(
            new IdempotentRequest("FollowUp", key, new { choice, channel, isWalkIn }),
            choice.DoctorId,
            await GetDatesAsync(choice),
            async context =>
            {
                await _followUps.RequireOneLeftAsync(context, originalId, channel);
                var original = await _appointments.GetAsync(originalId);
                await _phoneBookings.CheckIsNotDoctorAsync(context, await GetPhoneAsync(original));
                var (slot, availability) = await RequireAsync(context, choice, channel);
                CheckWithoutTime(context, choice, isWalkIn, availability);

                var isOnline = channel == SlotChannel.Online;
                var appointment = NewAppointment(
                    availability,
                    isOnline ? AppointmentSource.Online : isWalkIn ? AppointmentSource.WalkIn : AppointmentSource.Reception,
                    AppointmentStatus.Confirmed);
                appointment.Type = AppointmentType.FollowUp;
                appointment.OriginalAppointmentId = originalId;
                appointment.TenantPatientId = original.TenantPatientId;
                appointment.Language = language ?? original.Language;
                appointment.Price = availability.Service.Price;
                if (isOnline)
                {
                    await RequireOnlineTermsAsync(context, appointment, availability, slot.Date);
                }

                Fill(appointment, choice, slot);
                await _appointmentManager.CreateAsync(
                    context, appointment, isOnline ? AppointmentActor.Patient : AppointmentActor.Staff);
                if (isOnline)
                {
                    await TellStaffAsync(appointment, Notices.NewBooking);
                }

                if (!isWalkIn)
                {
                    await NotifyAsync(appointment, appointment.Status == AppointmentStatus.Confirmed
                        ? PatientMessage.Confirmed : PatientMessage.Received);
                }

                return appointment.Number;
            },
            () => LooksTakenAsync(choice, channel));
    }

    private async Task RequireOnlineTermsAsync(
        BookingContext context, Appointment appointment, Availability availability, DateOnly date)
    {
        var phone = await GetPhoneAsync(appointment);
        await _phoneBookings.CheckNewBookingAsync(context, phone, date);

        var settings = availability.Request.Settings;
        var needsNoDoctor = settings.AutoConfirm && !availability.Service.NeedsApproval;
        appointment.DepositDue = await _deposit.GetAsync(availability.Service);
        appointment.KeepDeposit = appointment.DepositDue > 0 && settings.KeepDepositAfterDeadline;
        appointment.ConfirmWhenPaid = needsNoDoctor && appointment.DepositDue > 0;
        if (!needsNoDoctor || appointment.DepositDue > 0 || await _phoneBookings.NeedsApprovalAsync(context, phone))
        {
            appointment.Status = AppointmentStatus.Pending;
        }
    }

    /// <summary>
    /// The patient cancels, no later than the deadline that they were shown when they booked. Doing it again changes
    /// nothing. The caller has proven their phone.
    /// </summary>
    public async Task CancelByPatientAsync(long appointmentId)
    {
        var current = await _transaction.ReadAsync(() => _appointments.GetAsync(appointmentId));

        await _transaction.RunAsync(current.DoctorId, GetDates(current), async context =>
        {
            var appointment = await _appointments.GetAsync(appointmentId);
            if (appointment.Status == AppointmentStatus.CancelledByPatient)
            {
                return false;
            }

            await RequireNotPresentAsync(context, appointmentId, isPatient: true);
            if (appointment.Status == AppointmentStatus.ReschedulingPending)
            {
                // Its page offers the refund instead
                throw context.Refuse(BookingRefusal.ChangeNotAllowed);
            }

            await RequireBeforeDeadlineAsync(context, appointment);
            await _appointmentManager.ChangeStatusAsync(
                appointment, AppointmentStatus.CancelledByPatient, AppointmentActor.Patient);
            await NotifyAsync(appointment, PatientMessage.CancelledByPatient);
            await TellStaffAsync(appointment, Notices.CancelledByPatient);

            return true;
        });
    }

    /// <summary>
    /// The patient moves the appointment to another free time of the same service and branch, once and no later than the
    /// deadline. It keeps its number, status and price. The caller has proven their phone.
    /// </summary>
    public async Task RescheduleByPatientAsync(
        Guid key, long appointmentId, int scheduleSessionId, DateOnly sessionDate, DateTime? startUtc)
    {
        var current = await _transaction.ReadAsync(() => _appointments.GetAsync(appointmentId));

        await MoveAsync(key, current, current.BranchId, scheduleSessionId, sessionDate, startUtc, AppointmentActor.Patient);
    }

    /// <summary>
    /// The clinic moves an open appointment to another free time of the same service, in any branch. An appointment that
    /// had lost its time gets back the status it had before, and otherwise the status stays.
    /// </summary>
    public async Task RescheduleByClinicAsync(
        Guid key, long appointmentId, int branchId, int scheduleSessionId, DateOnly sessionDate, DateTime? startUtc)
    {
        var current = await _transaction.ReadAsync(() => _appointments.GetAsync(appointmentId));

        await MoveAsync(key, current, branchId, scheduleSessionId, sessionDate, startUtc, AppointmentActor.Staff);
    }

    /// <summary>
    /// Approves an online request, also of a patient who is at the door, until its session is over. Doing it again
    /// changes nothing.
    /// </summary>
    public async Task ConfirmByClinicAsync(long appointmentId)
    {
        var current = await _transaction.ReadAsync(() => _appointments.GetAsync(appointmentId));

        await _transaction.RunAsync(current.DoctorId, GetDates(current), async context =>
        {
            var appointment = await _appointments.GetAsync(appointmentId);
            if (appointment.Status == AppointmentStatus.Confirmed)
            {
                return false;
            }

            var session = await _sessions.FirstOrDefaultAsync(appointment.ScheduleSessionId);
            if (ScheduleSession.GetEndUtc(session, appointment.SessionDate) <= context.Now)
            {
                throw new UserFriendlyException(L("AppointmentIsOver"));
            }

            await _appointmentManager.ChangeStatusAsync(
                appointment, AppointmentStatus.Confirmed, AppointmentActor.Staff);
            if (await GetStartAsync(appointment) > context.Now)
            {
                await NotifyAsync(appointment, PatientMessage.Confirmed);
            }

            return true;
        });
    }

    /// <summary>
    /// The clinic cancels, at any time before the visit. Doing it again changes nothing.
    /// </summary>
    /// <param name="isForPatient">The patient asked for it, so it is not the clinic that let them down.</param>
    public async Task CancelByClinicAsync(long appointmentId, bool isForPatient, string reason)
    {
        var current = await _transaction.ReadAsync(() => _appointments.GetAsync(appointmentId));

        await _transaction.RunAsync(current.DoctorId, GetDates(current), async context =>
        {
            var appointment = await _appointments.GetAsync(appointmentId);
            if (appointment.Status is AppointmentStatus.CancelledByDoctor or AppointmentStatus.CancelledByPatient)
            {
                return false;
            }

            await RequireNotPresentAsync(context, appointmentId, isPatient: false);
            var row = await _absences.FindOpenAsync(appointmentId);
            if (row != null)
            {
                await CancelAfterAbsenceAsync(
                    context, appointment, row, isForPatient ? AbsenceOutcome.RefundAsked : AbsenceOutcome.CancelledByClinic,
                    AppointmentActor.Staff, reason);

                return true;
            }

            var start = await GetStartAsync(appointment);
            appointment.KeepsPayment =
                isForPatient && appointment.KeepDeposit && !appointment.IsBeforeDeadline(start, context.Now);
            await _appointmentManager.ChangeStatusAsync(
                appointment,
                isForPatient ? AppointmentStatus.CancelledByPatient : AppointmentStatus.CancelledByDoctor,
                AppointmentActor.Staff,
                reason);
            if (start > context.Now)
            {
                await NotifyAsync(
                    appointment, isForPatient ? PatientMessage.CancelledByPatient : PatientMessage.CancelledByClinic);
            }

            return true;
        });
    }

    /// <summary>
    /// The doctor will not be there, and the patient chooses another time of the same service, in any branch. It keeps
    /// its number and price, and none of the limits of a move that the patient wants count. The caller has proven their
    /// phone.
    /// </summary>
    public async Task ChooseAfterAbsenceAsync(
        Guid key, long appointmentId, int branchId, int scheduleSessionId, DateOnly sessionDate, DateTime? startUtc)
    {
        var current = await _transaction.ReadAsync(() => _appointments.GetAsync(appointmentId));

        await MoveAsync(
            key, current, branchId, scheduleSessionId, sessionDate, startUtc, AppointmentActor.Patient, isAfterAbsence: true);
    }

    /// <summary>
    /// The doctor will not be there, and the patient wants no other time. What they paid is given back in full. Doing it
    /// again changes nothing. The caller has proven their phone.
    /// </summary>
    public async Task DeclineAfterAbsenceAsync(long appointmentId)
    {
        var current = await _transaction.ReadAsync(() => _appointments.GetAsync(appointmentId));

        await _transaction.RunAsync(current.DoctorId, GetDates(current), async context =>
        {
            var appointment = await _appointments.GetAsync(appointmentId);
            if (appointment.Status is AppointmentStatus.CancelledByDoctor or AppointmentStatus.CancelledByPatient)
            {
                return false;
            }

            var row = await _absences.FindOpenAsync(appointmentId) ??
                throw context.Refuse(BookingRefusal.ChangeNotAllowed);
            await CancelAfterAbsenceAsync(
                context, appointment, row, AbsenceOutcome.RefundAsked, AppointmentActor.Patient, null);
            await TellStaffAsync(appointment, Notices.CancelledByPatient);

            return true;
        });
    }

    /// <summary>It is always the clinic that let the patient down, so nothing that was paid is kept.</summary>
    private async Task CancelAfterAbsenceAsync(
        BookingContext context, Appointment appointment, EmergencyClosureAppointment row, AbsenceOutcome outcome,
        AppointmentActor actor, string reason)
    {
        appointment.KeepsPayment = false;
        await _appointmentManager.ChangeStatusAsync(appointment, AppointmentStatus.CancelledByDoctor, actor, reason);
        _absences.Close(row, outcome, actor, context.Now);
        await NotifyAsync(appointment, outcome == AbsenceOutcome.RefundAsked
            ? PatientMessage.CancelledByPatient : PatientMessage.CancelledByClinic);
    }

    private async Task MoveAsync(
        Guid key, Appointment current, int branchId, int scheduleSessionId, DateOnly sessionDate, DateTime? startUtc,
        AppointmentActor actor, bool isAfterAbsence = false)
    {
        var isPatient = actor == AppointmentActor.Patient;
        var channel = isPatient ? SlotChannel.Online : SlotChannel.Clinic;
        var appointmentId = current.Id;
        var choice = new SlotChoice(
            current.DoctorId, branchId, current.ServiceId, scheduleSessionId, sessionDate, startUtc,
            current.OriginalAppointmentId);

        await _transaction.RunOnceAsync(
            new IdempotentRequest("Reschedule", key, new { appointmentId, choice, isPatient, isAfterAbsence }),
            current.DoctorId,
            GetDates(current).Concat(await GetDatesAsync(choice)).ToList(),
            async context =>
            {
                var appointment = await _appointments.GetAsync(appointmentId);
                await RequireNotPresentAsync(context, appointmentId, isPatient);
                var row = await _absences.FindOpenAsync(appointmentId);
                if (isAfterAbsence && row == null)
                {
                    // The clinic has moved or cancelled it meanwhile, or the doctor is there after all
                    throw context.Refuse(BookingRefusal.ChangeNotAllowed);
                }

                if (isPatient && !isAfterAbsence)
                {
                    await RequireBeforeDeadlineAsync(context, appointment);
                }

                var isSame = appointment.ScheduleSessionId == scheduleSessionId &&
                             appointment.SessionDate == sessionDate && appointment.StartUtc == startUtc;
                var hasLostTime = appointment.Status == AppointmentStatus.ReschedulingPending;
                if (isPatient && !isAfterAbsence && (appointment.RescheduleCount >= Appointment.MaxPatientReschedules || isSame || hasLostTime))
                {
                    throw context.Refuse(BookingRefusal.ChangeNotAllowed);
                }

                if (!Appointment.OpenStatuses.Contains(appointment.Status) || isSame && !hasLostTime)
                {
                    throw new UserFriendlyException(L("AppointmentCannotMove"));
                }

                // Its old dates are locked too, or another request could be moving it
                context.RequireLocked(appointment.SessionDate, appointment.StartUtc, appointment.BlockedUntilUtc);
                var (slot, availability) = await RequireAsync(
                    context, choice, channel, appointmentId: appointmentId, isAfterAbsence: isAfterAbsence);
                CheckWithoutTime(context, choice, false, availability);
                if (isPatient && !isAfterAbsence && appointment.Source == AppointmentSource.Online)
                {
                    await _phoneBookings.CheckNewBookingAsync(
                        context, await GetPhoneAsync(appointment), slot.Date, appointmentId);
                }

                var oldStart = appointment.StartUtc;
                // A walk-in with a time is an appointment like any other, which the count tells
                var countsMove = row == null || appointment.IsWalkIn;
                Fill(appointment, choice, slot);
                appointment.DurationMinutes = availability.Service.DurationMinutes;
                appointment.BufferMinutes = availability.Service.BufferMinutes;
                await _appointmentManager.RescheduleAsync(
                    context, appointment, oldStart, actor, row?.ResumeStatus ?? AppointmentStatus.Confirmed, countsMove);
                if (row != null)
                {
                    _absences.Close(row, AbsenceOutcome.Moved, actor, context.Now, appointment);
                }

                await NotifyAsync(appointment, PatientMessage.Rescheduled);
                if (isPatient)
                {
                    await TellStaffAsync(appointment, Notices.MovedByPatient);
                }

                return appointment.Number;
            });
    }

    /// <summary>The queue decides about someone who is in the clinic now.</summary>
    private async Task RequireNotPresentAsync(BookingContext context, long appointmentId, bool isPatient)
    {
        var entry = await _queue.FirstOrDefaultAsync(e => e.AppointmentId == appointmentId);
        if (entry?.IsPresent == true)
        {
            throw isPatient
                ? context.Refuse(BookingRefusal.ChangeNotAllowed)
                : new UserFriendlyException(L("AppointmentPatientIsPresent"));
        }
    }

    /// <summary>When the patient has to be there: without a time of their own, when the session starts.</summary>
    public async Task<DateTime> GetStartAsync(Appointment appointment)
    {
        if (appointment.StartUtc != null)
        {
            return appointment.StartUtc.Value;
        }

        var session = await _sessions.FirstOrDefaultAsync(appointment.ScheduleSessionId);

        return EgyptTime.ToUtcBoundary(
            appointment.SessionDate.ToDateTime(session?.StartTime ?? TimeOnly.MinValue));
    }

    private async Task RequireBeforeDeadlineAsync(BookingContext context, Appointment appointment)
    {
        if (!appointment.IsBeforeDeadline(await GetStartAsync(appointment), context.Now))
        {
            throw context.Refuse(BookingRefusal.ChangeNotAllowed);
        }
    }

    private async Task<string> GetPhoneAsync(Appointment appointment)
    {
        var patient = await _tenantPatients.GetAsync(appointment.TenantPatientId);

        return (await _people.GetAsync(patient.PatientId)).Phone;
    }

    private Task NotifyAsync(Appointment appointment, PatientMessage message)
    {
        return _outbox.EnqueueAsync(PatientNotification.Type, new PatientNotification.Payload(appointment.Id, message));
    }

    /// <summary>Of what the patient did. What the staff did themselves is no news to them.</summary>
    private Task TellStaffAsync(Appointment appointment, string notice)
    {
        return _outbox.EnqueueAsync(StaffNotice.Type, new StaffNotice.Payload(notice, appointment.Id));
    }

    private static void CheckWithoutTime(
        BookingContext context, SlotChoice choice, bool isWalkIn, Availability availability)
    {
        if (choice.StartUtc != null)
        {
            return;
        }

        // Yesterday's session may still run; one that has ended was refused before
        var today = EgyptTime.Today(context.At);
        var session = availability.Request.Sessions.Single(s => s.Id == choice.ScheduleSessionId);
        if (isWalkIn ? choice.SessionDate > today : session.Mode != ScheduleMode.DailyCapacity)
        {
            throw context.Refuse(BookingRefusal.NotAvailable);
        }
    }

    /// <summary>
    /// The place if it can be booked, from what is in the database under the locks. A hold that is being confirmed had
    /// enough notice when it was made. After an absence a doctor who takes no new patients still owes this one a time.
    /// </summary>
    private async Task<(Slot Slot, Availability Availability)> RequireAsync(
        BookingContext context, SlotChoice choice, SlotChannel channel, long? holdId = null, long? appointmentId = null,
        bool ignoresAbsences = false, bool isAfterAbsence = false)
    {
        var asked = isAfterAbsence ? SlotChannel.Clinic : channel;
        if (await _eligibility.GetReasonAsync(context.DoctorId, asked, context.At) != null)
        {
            throw context.Refuse(BookingRefusal.NotAvailable);
        }

        var availability = await _availability.LoadAsync(
            ToQuery(choice, channel, context.Now, holdId, appointmentId) with
            {
                IgnoresAbsences = ignoresAbsences, At = context.Replay?.At
            });
        if (holdId != null)
        {
            availability.Request.Settings.MinNoticeMinutes = 0;
        }

        var slot = SlotCalculator.GetSlot(
            availability.Request, choice.ScheduleSessionId, choice.SessionDate, choice.StartUtc);
        if (slot?.IsAvailable != true)
        {
            var holder = availability.Request.PlacesHeldBy;
            if (holder != null && slot?.Reason is SlotUnavailableReason.Reserved or SlotUnavailableReason.Full)
            {
                throw new UserFriendlyException(L("ClinicPlacesHeldOffline", holder));
            }

            throw context.Refuse(IsTaken(slot) ? BookingRefusal.SlotTaken : BookingRefusal.NotAvailable);
        }

        if (context.Replay?.OnlyClinicPlaces == true && !SlotCalculator.IsClinicPlace(availability.Request, slot))
        {
            throw context.Refuse(BookingRefusal.SlotTaken);
        }

        return (slot, availability);
    }

    /// <summary>A hint to refuse early. What is wrong in another way is told under the locks.</summary>
    private async Task<bool> LooksTakenAsync(SlotChoice choice, SlotChannel channel)
    {
        var availability = await _availability.LoadAsync(ToQuery(choice, channel, Clock.Now, null));

        // If a device keeps the place, that is told under the locks
        return availability.Request.PlacesHeldBy == null && IsTaken(SlotCalculator.GetSlot(
            availability.Request, choice.ScheduleSessionId, choice.SessionDate, choice.StartUtc));
    }

    private static bool IsTaken(Slot slot)
    {
        return slot?.Reason != null && TakenReasons.Contains(slot.Reason.Value);
    }

    private static SlotChoice ToChoice(AppointmentHold hold)
    {
        return new SlotChoice(
            hold.DoctorId, hold.BranchId, hold.ServiceId, hold.ScheduleSessionId, hold.SessionDate, hold.StartUtc);
    }

    /// <summary>A place of the session can be on the day after it starts.</summary>
    private static AvailabilityQuery ToQuery(
        SlotChoice choice, SlotChannel channel, DateTime now, long? holdId, long? appointmentId = null)
    {
        return new AvailabilityQuery(
            choice.DoctorId, choice.BranchId, choice.ServiceId, choice.SessionDate, choice.SessionDate.AddDays(1),
            channel, now, holdId, appointmentId, choice.OriginalAppointmentId);
    }

    private async Task<IReadOnlyList<DateOnly>> GetDatesAsync(SlotChoice choice)
    {
        if (choice.SessionDate < ScheduleSession.MinDate || choice.SessionDate > ScheduleSession.MaxDate)
        {
            throw new UserFriendlyException(L("BookingNotAvailable"));
        }

        if (choice.StartUtc == null)
        {
            return BookingDates.For(choice.SessionDate, null, null);
        }

        // A start far from its session is never a place, and would lock dates without end
        var start = choice.StartUtc.Value;
        if (start.Kind != DateTimeKind.Utc ||
            Math.Abs((start - choice.SessionDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)).TotalDays) > 3)
        {
            throw new UserFriendlyException(L("BookingNotAvailable"));
        }

        var service = (await _transaction.ReadAsync(
            () => _availability.LoadAsync(ToQuery(choice, SlotChannel.Clinic, Clock.Now, null)))).Service;

        return BookingDates.For(
            choice.SessionDate, start, start.AddMinutes(service.DurationMinutes + service.BufferMinutes));
    }

    /// <summary>Whose locks a change of this appointment or hold needs.</summary>
    internal static IReadOnlyList<DateOnly> GetDates(BookedSlot booked)
    {
        return BookingDates.For(booked.SessionDate, booked.StartUtc, booked.BlockedUntilUtc);
    }

    /// <summary>An unknown hold and a wrong token look the same.</summary>
    private async Task<AppointmentHold> GetHoldAsync(Guid publicId, string token)
    {
        var hold = await _transaction.ReadAsync(() => FindHoldAsync(publicId));
        var isRight = hold != null && CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(hold.TokenHash), Encoding.ASCII.GetBytes(SecretToken.Hash(token ?? "")));

        return isRight ? hold : throw new EntityNotFoundException(typeof(AppointmentHold), publicId);
    }

    private async Task<AppointmentHold> FindHoldAsync(Guid publicId)
    {
        return await (await _holds.GetAllAsync()).AsNoTracking().FirstOrDefaultAsync(h => h.PublicId == publicId);
    }

    /// <summary>Copies what later changes of the setup must not touch.</summary>
    private static Appointment NewAppointment(
        Availability availability, AppointmentSource source, AppointmentStatus status)
    {
        var (service, settings) = (availability.Service, availability.Request.Settings);

        return new Appointment
        {
            Source = source,
            Status = status,
            ServiceName = service.NameAr,
            DurationMinutes = service.DurationMinutes,
            BufferMinutes = service.BufferMinutes,
            CancellationDeadlineHours = settings.CancellationDeadlineHours
        };
    }

    private static void Fill(BookedSlot row, SlotChoice choice, Slot slot)
    {
        row.BranchId = choice.BranchId;
        row.ServiceId = choice.ServiceId;
        row.ScheduleSessionId = slot.ScheduleSessionId;
        row.SessionDate = slot.SessionDate;
        row.LocalDate = slot.Date;
        row.StartTime = slot.StartTime;
        row.EndTime = slot.EndUtc == null ? null : TimeOnly.FromDateTime(EgyptTime.ToLocal(slot.EndUtc.Value));
        row.StartUtc = slot.StartUtc;
        row.EndUtc = slot.EndUtc;
        row.BlockedUntilUtc = slot.BlockedUntilUtc;
        row.UsesReservedSlot = slot.UsesReservedSlot;
    }
}

using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.Linq.Extensions;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Absences;
using Nabda.Authorization;
using Nabda.Bookings.Dto;
using Nabda.Branches;
using Nabda.Doctors;
using Nabda.Patients;
using Nabda.Services;
using Nabda.Services.Dto;
using Nabda.Text;
using Nabda.Validation;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Bookings;

/// <summary>
/// The appointments of the caller's clinic. What changes one has no unit of work: <see cref="BookingManager"/> opens its
/// own.
/// </summary>
[AbpAuthorize(
    PermissionNames.Clinic_Appointments_View,
    PermissionNames.Clinic_Appointments_Create,
    PermissionNames.Clinic_Appointments_Edit,
    PermissionNames.Clinic_Appointments_Confirm,
    PermissionNames.Clinic_Appointments_Cancel)]
public class AppointmentAppService : NabdaAppServiceBase, IAppointmentAppService
{
    private readonly BookingManager _bookings;
    private readonly BookingTransaction _transaction;
    private readonly DoctorAccess _doctorAccess;
    private readonly ClinicPatients _patients;
    private readonly AffectedAppointments _affected;
    private readonly AbsenceRecords _absences;
    private readonly IRepository<Appointment, long> _appointments;
    private readonly IRepository<AppointmentStatusHistory, long> _history;
    private readonly IRepository<Branch> _branches;

    public AppointmentAppService(
        BookingManager bookings,
        BookingTransaction transaction,
        DoctorAccess doctorAccess,
        ClinicPatients patients,
        AffectedAppointments affected,
        AbsenceRecords absences,
        IRepository<Appointment, long> appointments,
        IRepository<AppointmentStatusHistory, long> history,
        IRepository<Branch> branches)
    {
        _bookings = bookings;
        _transaction = transaction;
        _doctorAccess = doctorAccess;
        _patients = patients;
        _affected = affected;
        _absences = absences;
        _appointments = appointments;
        _history = history;
        _branches = branches;
    }

    [AbpAuthorize(PermissionNames.Clinic_Appointments_View)]
    public async Task<PagedResultDto<AppointmentDto>> GetAllAsync(GetAppointmentsDto input)
    {
        await _doctorAccess.CheckAsync(PermissionNames.Clinic_Appointments_View);
        var seesPhones = await IsGrantedAsync(PermissionNames.Clinic_Patients_View);
        var query = (await QueryAsync(seesPhones, input.Keyword))
            .WhereIf(input.From != null, a => a.Date >= input.From && a.Date <= input.To)
            .WhereIf(input.BranchId != null, a => a.BranchId == input.BranchId)
            .WhereIf(input.Status != null, a => a.Status == input.Status)
            .WhereIf(input.PatientId != null, a => a.PatientId == input.PatientId);

        var totalCount = await query.CountAsync();
        var items = await query
            .OrderBy(a => a.Date).ThenBy(a => a.StartTime).ThenBy(a => a.Id)
            .PageBy(input)
            .ToListAsync();

        return new PagedResultDto<AppointmentDto>(totalCount, items);
    }

    [AbpAuthorize(PermissionNames.Clinic_Appointments_View)]
    public async Task<ListResultDto<AppointmentDto>> GetWithoutDoctorAsync()
    {
        await _doctorAccess.CheckAsync(PermissionNames.Clinic_Appointments_View);
        var ids = (await _affected.GetWithoutDoctorAsync()).Select(a => a.Id).ToList();
        var items = await (await QueryAsync(await IsGrantedAsync(PermissionNames.Clinic_Patients_View), null))
            .Where(a => ids.Contains(a.Id))
            .OrderBy(a => a.Date).ThenBy(a => a.StartTime).ThenBy(a => a.Id)
            .ToListAsync();

        return new ListResultDto<AppointmentDto>(items);
    }

    [AbpAuthorize(PermissionNames.Clinic_Appointments_Edit)]
    public async Task SetContactedAsync(SetContactedDto input)
    {
        await _doctorAccess.CheckForWorkAsync(PermissionNames.Clinic_Appointments_Edit);
        var appointment = await _appointments.GetAsync(input.Id);
        if (input.IsContacted == (appointment.ContactedAt != null))
        {
            return; // Keeps who did it first
        }

        // From a list that is old by now: the appointment was moved, or the doctor will be there again
        if (input.IsContacted && (await _affected.GetWithoutDoctorAsync()).All(a => a.Id != input.Id))
        {
            throw new UserFriendlyException(L("AppointmentNotAffected"));
        }

        appointment.ContactedAt = input.IsContacted ? Clock.Now : null;
        appointment.ContactedByUserId = input.IsContacted ? AbpSession.UserId : null;
        await _absences.SetContactedAsync(input.Id, appointment.ContactedAt, appointment.ContactedByUserId);
    }

    [AbpAuthorize(PermissionNames.Clinic_Appointments_View)]
    public async Task<AppointmentDetailsDto> GetAsync(EntityDto<long> input)
    {
        await _doctorAccess.CheckAsync(PermissionNames.Clinic_Appointments_View);
        var found = await FindAsync(input.Id);
        var history = await _history.GetAll().AsNoTracking()
            .Where(h => h.AppointmentId == input.Id)
            .OrderBy(h => h.Id)
            .Select(h => new AppointmentChangeDto
            {
                Time = h.CreationTime,
                Action = h.Action,
                ActorType = h.ActorType,
                FromStatus = h.FromStatus,
                ToStatus = h.ToStatus,
                OldStart = h.OldStart,
                NewStart = h.NewStart,
                Reason = h.Reason
            })
            .ToListAsync();

        var booked = BookedProcedure.Parse(await _appointments.GetAll()
            .Where(a => a.Id == input.Id).Select(a => a.Requirements).SingleAsync());

        return new AppointmentDetailsDto
        {
            Id = found.Id,
            Number = found.Number,
            Status = found.Status,
            Source = found.Source,
            Type = found.Type,
            OriginalAppointmentId = found.OriginalAppointmentId,
            PatientId = found.PatientId,
            PatientName = found.PatientName,
            PatientPhone = found.PatientPhone,
            BranchId = found.BranchId,
            BranchName = found.BranchName,
            ServiceId = found.ServiceId,
            ServiceName = found.ServiceName,
            Price = found.Price,
            PaymentStatus = found.PaymentStatus,
            ContactedAt = found.ContactedAt,
            Date = found.Date,
            StartTime = found.StartTime,
            EndTime = found.EndTime,
            ScheduleSessionId = found.ScheduleSessionId,
            SessionDate = found.SessionDate,
            RescheduleCount = found.RescheduleCount,
            History = history,
            Requirements = ProcedureRequirementDto.Of(booked?.Details),
            PatientAge = booked?.PatientAge,
            PatientGender = booked?.PatientGender
        };
    }

    /// <summary>To show the patient, in the language of the request.</summary>
    [AbpAuthorize(PermissionNames.Clinic_Appointments_Create)]
    public PatientConsentDto GetConsent()
    {
        return new PatientConsentDto { Version = ConsentText.CurrentVersion, Text = ConsentText.Text };
    }

    [AbpAuthorize(PermissionNames.Clinic_Appointments_Create)]
    [UnitOfWork(IsDisabled = true)]
    public async Task<AppointmentDto> CreateAsync(CreateAppointmentDto input)
    {
        var doctorId = await CheckAsync(PermissionNames.Clinic_Appointments_Create);
        if (input.ConsentVersion != ConsentText.CurrentVersion)
        {
            throw new UserFriendlyException(L("PatientConsentRequired"));
        }

        if (input.IsWalkIn && input.StartUtc != null)
        {
            throw new UserFriendlyException(L("BookingNotAvailable"));
        }

        var number = await _bookings.BookByClinicAsync(
            input.Key.Value,
            new SlotChoice(doctorId, input.BranchId, input.ServiceId, input.ScheduleSessionId, input.SessionDate.Value,
                ToUtc(input.StartUtc)),
            input.IsWalkIn,
            input.PhoneNumber,
            new PatientDetails(
                input.FullName, input.ConsentVersion, input.Language,
                new PatientAnswers(input.Age, input.Gender, input.HasReferral)),
            ConsentChannel.Paper);

        return await _transaction.ReadAsync(async () =>
            await (await QueryAsync(await IsGrantedAsync(PermissionNames.Clinic_Patients_View), null))
                .SingleAsync(a => a.Number == number));
    }

    [AbpAuthorize(PermissionNames.Clinic_Appointments_Confirm)]
    [UnitOfWork(IsDisabled = true)]
    public async Task ConfirmAsync(EntityDto<long> input)
    {
        await CheckAsync(PermissionNames.Clinic_Appointments_Confirm);
        await _bookings.ConfirmByClinicAsync(input.Id);
    }

    [AbpAuthorize(PermissionNames.Clinic_Appointments_Cancel)]
    [UnitOfWork(IsDisabled = true)]
    public async Task CancelAsync(CancelAppointmentDto input)
    {
        await CheckAsync(PermissionNames.Clinic_Appointments_Cancel);
        await _bookings.CancelByClinicAsync(input.Id, input.IsForPatient, input.Reason.Trim());
    }

    [AbpAuthorize(PermissionNames.Clinic_Appointments_Edit)]
    [UnitOfWork(IsDisabled = true)]
    public async Task RescheduleAsync(RescheduleAppointmentDto input)
    {
        await CheckAsync(PermissionNames.Clinic_Appointments_Edit);
        await _bookings.RescheduleByClinicAsync(
            input.Key.Value, input.Id, input.BranchId, input.ScheduleSessionId, input.SessionDate.Value,
            ToUtc(input.StartUtc));
    }

    private Task<int> CheckAsync(string permission)
    {
        return _transaction.ReadAsync(() => _doctorAccess.CheckForWorkAsync(permission));
    }

    private static DateTime? ToUtc(DateTime? time)
    {
        return time == null ? null : DateTime.SpecifyKind(time.Value.ToUniversalTime(), DateTimeKind.Utc);
    }

    private async Task<AppointmentDto> FindAsync(long id)
    {
        return await (await QueryAsync(await IsGrantedAsync(PermissionNames.Clinic_Patients_View), null))
            .FirstOrDefaultAsync(a => a.Id == id) ?? throw new EntityNotFoundException(typeof(Appointment), id);
    }

    private async Task<IQueryable<AppointmentDto>> QueryAsync(bool seesPhones, string keyword)
    {
        var patients = await _patients.GetAllAsync();
        var seesPayments = await IsGrantedAsync(PermissionNames.Clinic_Payments_View);
        var name = ArabicText.Normalize(keyword);
        var number = keyword?.Trim().ToUpperInvariant();
        var phone = seesPhones && PhoneNumbers.TryNormalize(keyword, out var normalized) ? normalized : null;

        var branches = await _branches.GetAllAsync();
        var appointments = (await _appointments.GetAllAsync()).AsNoTracking();

        return from appointment in appointments
            join patient in patients on appointment.TenantPatientId equals patient.Id
            where name == "" || patient.NormalizedName.Contains(name) || patient.Phone == phone || appointment.Number == number
            select new AppointmentDto
            {
                Id = appointment.Id,
                Number = appointment.Number,
                Status = appointment.Status,
                Source = appointment.Source,
                Type = appointment.Type,
                OriginalAppointmentId = appointment.OriginalAppointmentId,
                PatientId = patient.Id,
                PatientName = patient.FullName,
                PatientPhone = seesPhones ? patient.Phone : null,
                BranchId = appointment.BranchId,
                BranchName = branches.Where(b => b.Id == appointment.BranchId).Select(b => b.Name).FirstOrDefault(),
                ServiceId = appointment.ServiceId,
                ServiceName = appointment.ServiceName,
                Price = appointment.Price + appointment.ExtraCharges,
                PaymentStatus = seesPayments ? appointment.PaymentStatus : null,
                ContactedAt = appointment.ContactedAt,
                Date = appointment.LocalDate,
                StartTime = appointment.StartTime,
                EndTime = appointment.EndTime,
                ScheduleSessionId = appointment.ScheduleSessionId,
                SessionDate = appointment.SessionDate,
                RescheduleCount = appointment.RescheduleCount
            };
    }
}

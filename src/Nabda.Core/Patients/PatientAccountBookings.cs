using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Bookings;
using Nabda.Data;
using Nabda.Doctors;
using Nabda.Scheduling;
using Nabda.Timing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Patients;

/// <summary>One line in a patient's list.</summary>
public class AccountBooking
{
    public string Number { get; set; }

    public AppointmentStatus Status { get; set; }

    public AppointmentPaymentStatus PaymentStatus { get; set; }

    /// <summary>The clinic has to give money back.</summary>
    public bool OwesRefund { get; set; }

    public string PatientName { get; set; }

    public string DoctorName { get; set; }

    public string ServiceName { get; set; }

    public DateOnly Date { get; set; }

    public TimeOnly? Time { get; set; }

    public TimeOnly SessionStart { get; set; }
}

/// <summary>Reads the appointments of a patient's account, in every clinic they went to.</summary>
public class PatientAccountBookings : DomainService
{
    private readonly IRepository<Appointment, long> _appointments;
    private readonly IRepository<TenantPatient, long> _tenantPatients;
    private readonly IRepository<Patient, long> _patients;
    private readonly IRepository<Doctor> _doctors;
    private readonly IRepository<ScheduleSession> _sessions;

    public PatientAccountBookings(
        IRepository<Appointment, long> appointments,
        IRepository<TenantPatient, long> tenantPatients,
        IRepository<Patient, long> patients,
        IRepository<Doctor> doctors,
        IRepository<ScheduleSession> sessions)
    {
        _appointments = appointments;
        _tenantPatients = tenantPatients;
        _patients = patients;
        _doctors = doctors;
        _sessions = sessions;
    }

    /// <param name="isUpcoming">
    /// Open ones from today on, the next one first. Otherwise all others, the last one first.
    /// </param>
    [UnitOfWork]
    public virtual async Task<(int Total, List<AccountBooking> Items)> GetAsync(
        long userId, bool isUpcoming, int skip, int take)
    {
        var today = EgyptTime.Today(Clock.Now);

        // Every table is read through the account's own patients, also a session or doctor that is gone by now
        using (CurrentUnitOfWork.DisableFilter(
                   NabdaDataFilters.ClinicData, NabdaDataFilters.OwnerDoctor, AbpDataFilters.MustHaveTenant,
                   AbpDataFilters.MayHaveTenant, AbpDataFilters.SoftDelete))
        {
            var owing = (await _appointments.GetAllAsync()).Where(Appointment.OwesRefund).Select(a => a.Id);
            var mine =
                from appointment in await _appointments.GetAllAsync()
                join tenantPatient in await _tenantPatients.GetAllAsync()
                    on appointment.TenantPatientId equals tenantPatient.Id
                join patient in await _patients.GetAllAsync() on tenantPatient.PatientId equals patient.Id
                where patient.UserId == userId
                select new { Appointment = appointment, tenantPatient.FullName };

            mine = isUpcoming
                ? mine.Where(m => Appointment.OpenStatuses.Contains(m.Appointment.Status) &&
                                  (m.Appointment.LocalDate >= today ||
                                   m.Appointment.Status == AppointmentStatus.ReschedulingPending))
                : mine.Where(m => !Appointment.OpenStatuses.Contains(m.Appointment.Status) ||
                                  m.Appointment.LocalDate < today &&
                                  m.Appointment.Status != AppointmentStatus.ReschedulingPending);
            var total = await mine.CountAsync();
            var ordered = isUpcoming
                ? mine.OrderBy(m => m.Appointment.LocalDate).ThenBy(m => m.Appointment.StartTime).ThenBy(m => m.Appointment.Id)
                : mine.OrderByDescending(m => m.Appointment.LocalDate).ThenByDescending(m => m.Appointment.StartTime)
                    .ThenByDescending(m => m.Appointment.Id);

            var items = await (
                from m in ordered.Skip(skip).Take(take)
                join doctor in await _doctors.GetAllAsync() on m.Appointment.DoctorId equals doctor.Id
                join session in await _sessions.GetAllAsync() on m.Appointment.ScheduleSessionId equals session.Id
                select new AccountBooking
                {
                    Number = m.Appointment.Number,
                    Status = m.Appointment.Status,
                    PaymentStatus = m.Appointment.PaymentStatus,
                    OwesRefund = owing.Contains(m.Appointment.Id),
                    PatientName = m.FullName,
                    DoctorName = doctor.FullName,
                    ServiceName = m.Appointment.ServiceName,
                    Date = m.Appointment.LocalDate,
                    Time = m.Appointment.StartTime,
                    SessionStart = session.StartTime
                }).AsNoTracking().ToListAsync();

            // A join does not promise to keep the order
            items = isUpcoming
                ? items.OrderBy(i => i.Date).ThenBy(i => i.Time ?? i.SessionStart).ToList()
                : items.OrderByDescending(i => i.Date).ThenByDescending(i => i.Time ?? i.SessionStart).ToList();

            return (total, items);
        }
    }
}

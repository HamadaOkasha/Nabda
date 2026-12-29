using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Bookings;
using Nabda.Doctors;
using Nabda.Patients;
using Nabda.Payments;
using Nabda.Queue;
using Nabda.Reports.Dto;
using Nabda.Timing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Reports;

/// <summary>What a clinic sees first. Each part needs the permission of the page that has the rest.</summary>
[AbpAuthorize(PermissionNames.Clinic_Appointments_View, PermissionNames.Clinic_Payments_View, PermissionNames.Clinic_Reports)]
public class DashboardAppService : NabdaAppServiceBase, IDashboardAppService
{
    private const int NextDays = 7;

    private readonly DoctorAccess _doctorAccess;
    private readonly AffectedAppointments _affected;
    private readonly IRepository<Appointment, long> _appointments;
    private readonly IRepository<AppointmentPayment, long> _payments;
    private readonly IRepository<TenantPatient, long> _patients;
    private readonly IRepository<QueueEntry, long> _queue;

    public DashboardAppService(
        DoctorAccess doctorAccess,
        AffectedAppointments affected,
        IRepository<Appointment, long> appointments,
        IRepository<AppointmentPayment, long> payments,
        IRepository<TenantPatient, long> patients,
        IRepository<QueueEntry, long> queue)
    {
        _doctorAccess = doctorAccess;
        _affected = affected;
        _appointments = appointments;
        _payments = payments;
        _patients = patients;
        _queue = queue;
    }

    public async Task<ClinicDashboardDto> GetClinicAsync()
    {
        var today = EgyptTime.Today(Clock.Now);
        var result = new ClinicDashboardDto();
        if (await IsGrantedAsync(PermissionNames.Clinic_Appointments_View))
        {
            await _doctorAccess.CheckAsync(PermissionNames.Clinic_Appointments_View);
            result.Appointments = await GetDayAsync(today);
        }

        if (await IsGrantedAsync(PermissionNames.Clinic_Payments_View))
        {
            await _doctorAccess.CheckAsync(PermissionNames.Clinic_Payments_View);
            result.WaitingReceipts = await _payments.CountAsync(p => p.Status == AppointmentPaymentReview.Waiting);
        }

        if (await IsGrantedAsync(PermissionNames.Clinic_Reports))
        {
            await _doctorAccess.CheckAsync(PermissionNames.Clinic_Reports);
            result.Figures = await GetFiguresAsync(today);
        }

        return result;
    }

    private async Task<ClinicDayDto> GetDayAsync(DateOnly today)
    {
        var last = today.AddDays(NextDays);
        var ofToday = await _appointments.GetAll()
            .Where(a => a.LocalDate == today)
            .GroupBy(a => a.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Status, g => g.Count);
        var cancelled = Count(AppointmentStatus.CancelledByDoctor) + Count(AppointmentStatus.CancelledByPatient);

        return new ClinicDayDto
        {
            Today = ofToday.Values.Sum() - cancelled,
            ConfirmedToday = Count(AppointmentStatus.Confirmed),
            WaitingNow = await _queue.CountAsync(q =>
                q.QueueDate == today && (q.Status == QueueStatus.Waiting || q.Status == QueueStatus.Called)),
            CompletedToday = Count(AppointmentStatus.Completed),
            MissedToday = Count(AppointmentStatus.NoShow),
            CancelledToday = cancelled,
            Pending = await _appointments.CountAsync(a => a.LocalDate >= today && a.Status == AppointmentStatus.Pending),
            NextDays = await _appointments.CountAsync(a =>
                a.LocalDate > today && a.LocalDate <= last && Appointment.OpenStatuses.Contains(a.Status)),
            WithoutDoctor = (await _affected.GetWithoutDoctorAsync()).Count
        };

        int Count(AppointmentStatus status) => ofToday.GetValueOrDefault(status);
    }

    private async Task<ClinicFiguresDto> GetFiguresAsync(DateOnly today)
    {
        var month = new DateOnly(today.Year, today.Month, 1);
        var monthStart = EgyptTime.ToUtcBoundary(month.ToDateTime(TimeOnly.MinValue));
        var completed = _appointments.GetAll().Where(a => a.Status == AppointmentStatus.Completed);

        return new ClinicFiguresDto
        {
            ValueToday = await completed.Where(a => a.LocalDate == today).SumAsync(a => a.Price + a.ExtraCharges),
            ValueThisMonth = await completed.Where(a => a.LocalDate >= month && a.LocalDate <= today).SumAsync(a => a.Price + a.ExtraCharges),
            FollowUpsThisMonth = await completed.CountAsync(a =>
                a.Type == AppointmentType.FollowUp && a.LocalDate >= month && a.LocalDate <= today),
            Patients = await _patients.CountAsync(),
            NewPatientsThisMonth = await _patients.CountAsync(p => p.CreationTime >= monthStart)
        };
    }
}

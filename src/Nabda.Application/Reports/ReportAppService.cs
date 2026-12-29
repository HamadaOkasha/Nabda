using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Runtime.Session;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Bookings;
using Nabda.Branches;
using Nabda.Doctors;
using Nabda.Notifications;
using Nabda.Reports.Dto;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Reports;

[AbpAuthorize(PermissionNames.Clinic_Reports)]
public class ReportAppService : NabdaAppServiceBase, IReportAppService
{
    private readonly DoctorAccess _doctorAccess;
    private readonly MessageUsage _usage;
    private readonly IRepository<Appointment, long> _appointments;
    private readonly IRepository<Branch> _branches;

    public ReportAppService(
        DoctorAccess doctorAccess,
        MessageUsage usage,
        IRepository<Appointment, long> appointments,
        IRepository<Branch> branches)
    {
        _doctorAccess = doctorAccess;
        _usage = usage;
        _appointments = appointments;
        _branches = branches;
    }

    public async Task<MonthlyReportDto> GetMonthAsync(GetMonthlyReportDto input)
    {
        await _doctorAccess.CheckAsync(PermissionNames.Clinic_Reports);
        var tenantId = AbpSession.GetTenantId();
        var first = new DateOnly(input.Year, input.Month, 1);
        var end = first.AddMonths(1);
        var groups = await _appointments.GetAll()
            .Where(a => a.LocalDate >= first && a.LocalDate < end)
            .GroupBy(a => new { a.Status, a.Source, a.Type, a.BranchId })
            .Select(g => new
            {
                g.Key.Status, g.Key.Source, g.Key.Type, g.Key.BranchId, Count = g.Count(), Value = g.Sum(a => a.Price + a.ExtraCharges)
            })
            .ToListAsync();
        var names = await _branches.GetAll().ToDictionaryAsync(b => b.Id, b => b.Name);

        return new MonthlyReportDto
        {
            Total = groups.Sum(g => g.Count),
            Online = CountSource(AppointmentSource.Online),
            Reception = CountSource(AppointmentSource.Reception),
            WalkIn = CountSource(AppointmentSource.WalkIn),
            Completed = CountStatus(AppointmentStatus.Completed),
            CompletedOnline = groups.Where(g =>
                g.Status == AppointmentStatus.Completed && g.Source == AppointmentSource.Online).Sum(g => g.Count),
            FollowUps = groups.Where(g => g.Type == AppointmentType.FollowUp).Sum(g => g.Count),
            CompletedFollowUps = groups.Where(g =>
                g.Type == AppointmentType.FollowUp && g.Status == AppointmentStatus.Completed).Sum(g => g.Count),
            CompletedValue = groups.Where(g => g.Status == AppointmentStatus.Completed).Sum(g => g.Value),
            CancelledByClinic = CountStatus(AppointmentStatus.CancelledByDoctor),
            CancelledByPatient = CountStatus(AppointmentStatus.CancelledByPatient),
            Missed = CountStatus(AppointmentStatus.NoShow),
            Open = groups.Where(g => Appointment.OpenStatuses.Contains(g.Status)).Sum(g => g.Count),
            Branches = groups.GroupBy(g => g.BranchId)
                .Select(b => new BranchFiguresDto
                {
                    Name = names.GetValueOrDefault(b.Key),
                    Total = b.Sum(g => g.Count),
                    Completed = b.Where(g => g.Status == AppointmentStatus.Completed).Sum(g => g.Count),
                    CompletedValue = b.Where(g => g.Status == AppointmentStatus.Completed).Sum(g => g.Value)
                })
                .OrderByDescending(b => b.Total).ThenBy(b => b.Name)
                .ToList(),
            MessagesSent = await _usage.CountAsync(tenantId, first),
            MessageAllowance = await _usage.GetAllowanceAsync(tenantId)
        };

        int CountSource(AppointmentSource source) => groups.Where(g => g.Source == source).Sum(g => g.Count);

        int CountStatus(AppointmentStatus status) => groups.Where(g => g.Status == status).Sum(g => g.Count);
    }
}

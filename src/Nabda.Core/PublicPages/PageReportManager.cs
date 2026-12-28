using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.PublicPages;

public class PageReportManager : DomainService
{
    /// <summary>More say nothing new, and would let anyone fill the table.</summary>
    public const int MaxOpenPerDoctor = 50;

    private readonly PublicDoctorFinder _finder;
    private readonly IRepository<PageReport, long> _reports;

    public PageReportManager(PublicDoctorFinder finder, IRepository<PageReport, long> reports)
    {
        _finder = finder;
        _reports = reports;
    }

    /// <returns>False if there is no such page. A visitor is not told that there are too many reports.</returns>
    [UnitOfWork]
    public virtual async Task<bool> AddAsync(string slug, PageReportReason reason, string details)
    {
        details = string.IsNullOrWhiteSpace(details) ? null : details.Trim();
        if (!Enum.IsDefined(reason) || details?.Length > PageReport.MaxDetailsLength ||
            (reason == PageReportReason.Other && details == null))
        {
            throw new UserFriendlyException(L("ReportNotComplete"));
        }

        var doctor = await _finder.FindAsync(slug);
        if (doctor == null)
        {
            return false;
        }

        if (await _reports.CountAsync(r => r.DoctorId == doctor.Id && r.ClosedAt == null) < MaxOpenPerDoctor)
        {
            await _reports.InsertAsync(new PageReport { DoctorId = doctor.Id, Reason = reason, Details = details });
        }

        return true;
    }

    /// <summary>Closes the reports of a doctor up to the last one that the employee has seen.</summary>
    [UnitOfWork]
    public virtual async Task CloseAsync(int doctorId, long lastReportId, long userId)
    {
        var reports = await _reports.GetAll()
            .Where(r => r.DoctorId == doctorId && r.Id <= lastReportId && r.ClosedAt == null)
            .ToListAsync();
        foreach (var report in reports)
        {
            report.ClosedAt = Clock.Now;
            report.ClosedByUserId = userId;
        }
    }
}

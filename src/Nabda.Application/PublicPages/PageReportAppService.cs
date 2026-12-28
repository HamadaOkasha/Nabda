using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Linq.Extensions;
using Abp.Runtime.Session;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Doctors;
using Nabda.PublicPages.Dto;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.PublicPages;

/// <summary>What visitors have reported, for the employees who can hide a page.</summary>
[AbpAuthorize(PermissionNames.Platform_Doctors_Hide)]
public class PageReportAppService : NabdaAppServiceBase, IPageReportAppService
{
    private readonly PageReportManager _manager;
    private readonly PublicSiteAddress _address;
    private readonly IRepository<PageReport, long> _reports;
    private readonly IRepository<Doctor> _doctors;

    public PageReportAppService(
        PageReportManager manager,
        PublicSiteAddress address,
        IRepository<PageReport, long> reports,
        IRepository<Doctor> doctors)
    {
        _manager = manager;
        _address = address;
        _reports = reports;
        _doctors = doctors;
    }

    public async Task<PagedResultDto<ReportedDoctorDto>> GetAllAsync(GetPageReportsInput input)
    {
        var open = _reports.GetAll().Where(r => r.ClosedAt == null);
        var query = _doctors.GetAll().Where(d => open.Any(r => r.DoctorId == d.Id));

        var totalCount = await query.CountAsync();
        var doctors = await query
            .OrderBy(d => open.Where(r => r.DoctorId == d.Id).Min(r => r.Id))
            .PageBy(input)
            .Select(d => new { d.Id, d.FullName, d.Slug, IsHidden = d.HiddenAt != null })
            .ToListAsync();
        var ids = doctors.Select(d => d.Id).ToList();
        var reports = (await open.AsNoTracking().Where(r => ids.Contains(r.DoctorId)).OrderBy(r => r.Id).ToListAsync())
            .ToLookup(r => r.DoctorId);

        return new PagedResultDto<ReportedDoctorDto>(totalCount, doctors
            .Where(d => reports.Contains(d.Id)) // Another employee may have closed them meanwhile
            .Select(d => new ReportedDoctorDto
            {
                DoctorId = d.Id,
                DoctorName = d.FullName,
                PageAddress = _address.Root + PublicSiteAddress.DoctorPath("ar", d.Slug),
                IsHidden = d.IsHidden,
                LastReportId = reports[d.Id].Last().Id,
                Reports = reports[d.Id]
                    .Select(r => new PageReportDto { Reason = r.Reason, Details = r.Details, CreationTime = r.CreationTime })
                    .ToList()
            })
            .ToList());
    }

    public Task CloseAsync(ClosePageReportsInput input)
    {
        return _manager.CloseAsync(input.DoctorId, input.LastReportId, AbpSession.GetUserId());
    }
}

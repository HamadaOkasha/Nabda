using Abp.Application.Services;
using Abp.Auditing;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Branches;
using Nabda.Data;
using Nabda.Doctors;
using Nabda.Files;
using Nabda.Geography;
using Nabda.Payments;
using Nabda.PublicPages.Dto;
using Nabda.Scheduling;
using Nabda.Services;
using Nabda.Services.Dto;
using Nabda.Specialties;
using Nabda.Timing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.PublicPages;

/// <summary>What the public pages show. For the Razor pages only: it is not an API.</summary>
[RemoteService(false)]
[AbpAllowAnonymous]
[DisableAuditing]
public class PublicDoctorAppService : NabdaAppServiceBase, IPublicDoctorAppService
{
    /// <summary>A sitemap may list 50,000 addresses, and each doctor has two. The rest is for the lists.</summary>
    private const int MaxSlugs = 20_000;

    private readonly PublicDoctorFinder _finder;
    private readonly PageReportManager _reports;
    private readonly StoredFileManager _files;
    private readonly IRepository<Specialty> _specialties;
    private readonly IRepository<GeoUnit> _geoUnits;
    private readonly IRepository<Branch> _branches;
    private readonly IRepository<Service> _services;
    private readonly IRepository<ServiceBranch> _serviceBranches;
    private readonly ServiceDeposit _deposit;
    private readonly IRepository<ScheduleSession> _sessions;
    private readonly ProcedureRules _procedures;

    public PublicDoctorAppService(
        PublicDoctorFinder finder,
        PageReportManager reports,
        StoredFileManager files,
        IRepository<Specialty> specialties,
        IRepository<GeoUnit> geoUnits,
        IRepository<Branch> branches,
        IRepository<Service> services,
        IRepository<ServiceBranch> serviceBranches,
        ServiceDeposit deposit,
        IRepository<ScheduleSession> sessions,
        ProcedureRules procedures)
    {
        _finder = finder;
        _reports = reports;
        _files = files;
        _specialties = specialties;
        _geoUnits = geoUnits;
        _branches = branches;
        _services = services;
        _serviceBranches = serviceBranches;
        _deposit = deposit;
        _sessions = sessions;
        _procedures = procedures;
    }

    [UnitOfWork(false)] // The booking pages have none
    public virtual async Task<PublicDoctorDto> FindAsync(string slug)
    {
        var page = await ReadAsync(slug);
        if (page?.Branches.Count == 0)
        {
            // The last branch was closed, or the doctor became a clinic, while the page was being read
            page = await ReadAsync(slug);
        }

        return page?.Branches.Count > 0 ? page : null;
    }

    private async Task<PublicDoctorDto> ReadAsync(string slug)
    {
        var doctor = await _finder.FindAsync(slug);
        if (doctor == null)
        {
            return null;
        }

        var now = Clock.Now;
        var specialty = await _specialties.GetAll().AsNoTracking().SingleAsync(s => s.Id == doctor.SpecialtyId);
        var isApproved = doctor.FinalApprovedAt != null;
        var page = new PublicDoctorDto
        {
            Slug = doctor.Slug,
            Name = doctor.FullName,
            Specialty = PublicNames.Pick(specialty.NameAr, specialty.NameEn),
            Title = isApproved ? doctor.ApprovedTitle : null,
            IsApproved = isApproved,
            YearsOfExperience = doctor.YearsOfExperience,
            Qualifications = doctor.Qualifications,
            Bio = doctor.Bio,
            PhotoId = doctor.ProfileImageId,
            BookingState = await _finder.GetBookingStateAsync(doctor, now)
        };

        // The rows of this doctor only: in their clinic, or without a clinic before payment
        using (CurrentUnitOfWork.SetTenantId(doctor.TenantId))
        using (CurrentUnitOfWork.DisableFilter(NabdaDataFilters.OwnerDoctor))
        {
            var branches = await _branches.GetAll().AsNoTracking()
                .Where(b => b.OwnerDoctorId == doctor.Id && b.IsPublished && b.IsActive)
                .OrderBy(b => b.Id)
                .ToListAsync();

            page.Branches = await ToDtosAsync(branches, doctor.Id, EgyptTime.Today(now));
            page.Services = await GetServicesAsync(branches, doctor.Id);
        }

        return page;
    }

    public async Task<StoredFileDownload> FindPhotoAsync(Guid id)
    {
        return await _finder.IsPublicPhotoAsync(id) ? await _files.OpenPublicPhotoAsync(id) : null;
    }

    public Task<bool> ReportAsync(string slug, PageReportReason reason, string details) => _reports.AddAsync(slug, reason, details);

    public Task<List<string>> GetSlugsAsync() => _finder.GetSlugsAsync(MaxSlugs);

    private async Task<List<PublicBranchDto>> ToDtosAsync(List<Branch> branches, int doctorId, DateOnly today)
    {
        var geoUnitIds = branches.Select(b => b.GeoUnitId).ToList();
        var geoUnits = await _geoUnits.GetAll().AsNoTracking()
            .Include(u => u.Parent).ThenInclude(u => u.Parent).ThenInclude(u => u.Parent)
            .Where(u => geoUnitIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id);

        // Extra sessions on one date are not part of a usual week
        var sessions = await _sessions.GetAll().AsNoTracking()
            .Where(s => s.OwnerDoctorId == doctorId && (s.ValidTo == null || (s.ValidTo >= today && s.ValidTo != s.ValidFrom)))
            .ToListAsync();
        var week = Enumerable.Range(0, 7).Select(today.AddDays).ToList();

        return branches.Select(b => new PublicBranchDto
        {
            Id = b.Id,
            Name = b.Name,
            Address = b.Address,
            Places = PublicNames.Places(geoUnits[b.GeoUnitId]),
            Phone = b.Phone,
            Latitude = b.Latitude,
            Longitude = b.Longitude,
            Hours = sessions.Where(s => s.BranchId == b.Id && week.Any(s.OccursOn))
                .Select(s => new PublicHoursDto { Day = s.DayOfWeek, From = s.StartTime, To = s.EndTime })
                .OrderBy(h => ((int)h.Day + 1) % 7) // The week starts on Saturday
                .ThenBy(h => h.From)
                .ToList()
        }).ToList();
    }

    private async Task<List<PublicServiceDto>> GetServicesAsync(List<Branch> branches, int doctorId)
    {
        var services = await _services.GetAll().AsNoTracking()
            .Where(s => s.OwnerDoctorId == doctorId && s.IsActive)
            .OrderBy(s => s.Type).ThenBy(s => s.Id)
            .ToListAsync();
        var links = await _serviceBranches.GetAll().AsNoTracking()
            .Where(l => l.OwnerDoctorId == doctorId)
            .Select(l => new { l.ServiceId, l.BranchId })
            .ToListAsync();

        var requirements = await _procedures.GetAsync(services);

        // Only a clinic takes bookings, and so deposits
        var deposits = new Dictionary<int, decimal>();
        var withDeposit = services
            .Where(s => s.TenantId != null && s.IsBookedOnline && ServiceDeposit.GetDue(s) > 0).ToList();
        if (withDeposit.Count > 0 && await _deposit.CanTransferAsync())
        {
            deposits = withDeposit.ToDictionary(s => s.Id, ServiceDeposit.GetDue);
        }

        return services
            .Select(s => (Service: s, Branches: branches
                .Where(b => links.Any(l => l.ServiceId == s.Id && l.BranchId == b.Id)).ToList()))
            .Where(s => s.Branches.Count > 0)
            .Select(s => new PublicServiceDto
            {
                Id = s.Service.Id,
                BranchIds = s.Branches.Select(b => b.Id).ToList(),
                CanBook = s.Service.IsBookedOnline,
                NeedsConsultation = s.Service.Type == ServiceType.Procedure,
                Name = PublicNames.Pick(s.Service.NameAr, s.Service.NameEn),
                Description = s.Service.Description,
                Price = s.Service.Price,
                DepositDue = deposits.GetValueOrDefault(s.Service.Id),
                DurationMinutes = s.Service.DurationMinutes,
                Requirements = ProcedureRequirementDto.Of(requirements.GetValueOrDefault(s.Service.Id)),
                OnlyInBranches = s.Branches.Count == branches.Count ? null : s.Branches.Select(b => b.Name).ToList()
            })
            .ToList();
    }
}

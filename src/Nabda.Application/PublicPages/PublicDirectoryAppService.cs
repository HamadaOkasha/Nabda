using Abp.Application.Services;
using Abp.Auditing;
using Abp.Authorization;
using Abp.Configuration;
using Abp.Domain.Repositories;
using Abp.Runtime.Caching;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Branches;
using Nabda.Configuration;
using Nabda.Configuration.Dto;
using Nabda.Data;
using Nabda.Doctors;
using Nabda.Geography;
using Nabda.PublicPages.Dto;
using Nabda.Specialties;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.PublicPages;

/// <summary>Finds doctors for visitors. For the Razor pages only: it is not an API.</summary>
[RemoteService(false)]
[AbpAllowAnonymous]
[DisableAuditing]
public class PublicDirectoryAppService : NabdaAppServiceBase, IPublicDirectoryAppService
{
    public const string CacheName = "Nabda.PublicDirectory";
    public const string CardCacheName = "Nabda.PublicDirectory.Cards";

    private const int PageSize = 10;

    // Every page with a search form needs the counts. The doctors themselves are always read as they are now
    private static readonly TimeSpan CacheTime = TimeSpan.FromMinutes(5);

    // Whether they can be booked and where, for the list only. Their own page and a booking read it as it is now
    private static readonly TimeSpan CardCacheTime = TimeSpan.FromMinutes(1);

    private readonly PublicDoctorFinder _finder;
    private readonly IRepository<Specialty> _specialties;
    private readonly IRepository<GeoUnit> _geoUnits;
    private readonly IRepository<Branch> _branches;
    private readonly ICacheManager _cacheManager;

    public PublicDirectoryAppService(
        PublicDoctorFinder finder,
        IRepository<Specialty> specialties,
        IRepository<GeoUnit> geoUnits,
        IRepository<Branch> branches,
        ICacheManager cacheManager)
    {
        _finder = finder;
        _specialties = specialties;
        _geoUnits = geoUnits;
        _branches = branches;
        _cacheManager = cacheManager;
    }

    public async Task<PublicDirectoryDto> GetAsync()
    {
        var branches = await GetBranchesAsync();

        return new PublicDirectoryDto
        {
            Specialties = Count(branches, b => b.Specialty),
            Governorates = Count(branches, b => b.Governorate)
                .Select(g => new PublicPlaceDto
                {
                    Id = g.Id,
                    Name = g.Name,
                    Slug = g.Slug,
                    DoctorCount = g.DoctorCount,
                    Markazes = Count(branches.Where(b => b.Governorate.Id == g.Id), b => b.Markaz)
                })
                .ToList()
        };
    }

    public async Task<PublicSearchResultDto> SearchAsync(PublicSearchInput input)
    {
        var (totalCount, doctors) = await _finder.SearchAsync(
            DoctorSearchWords.From(input.Text), input.SpecialtyId, input.PlaceId, (input.Page - 1) * PageSize, PageSize);

        var specialtyIds = doctors.Select(d => d.SpecialtyId).ToList();
        var specialties = await _specialties.GetAll().AsNoTracking()
            .Where(s => specialtyIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id);
        var result = new PublicSearchResultDto
        {
            TotalCount = totalCount,
            PageCount = Math.Min((totalCount + PageSize - 1) / PageSize, PublicSearchInput.MaxPage),
            Doctors = new List<PublicDoctorSummaryDto>()
        };
        foreach (var doctor in doctors)
        {
            var specialty = specialties[doctor.SpecialtyId];
            var card = await GetCardAsync(doctor);
            result.Doctors.Add(new PublicDoctorSummaryDto
            {
                Slug = doctor.Slug,
                Name = doctor.FullName,
                Specialty = PublicNames.Pick(specialty.NameAr, specialty.NameEn),
                Title = doctor.FinalApprovedAt == null ? null : doctor.ApprovedTitle,
                YearsOfExperience = doctor.YearsOfExperience,
                PhotoId = doctor.ProfileImageId,
                BookingState = card.State,
                Places = card.Places
            });
        }

        return result;
    }

    public async Task<PublicDoctorListDto> FindListAsync(int specialtyId, int? placeId, int page)
    {
        var specialty = await _specialties.GetAll().AsNoTracking().SingleOrDefaultAsync(s => s.Id == specialtyId);
        var place = placeId == null
            ? null
            : await _geoUnits.GetAll().AsNoTracking().SingleOrDefaultAsync(u => u.Id == placeId && u.Level == GeoLevel.Markaz);
        if (specialty == null || (placeId != null && place == null))
        {
            return null;
        }

        var result = await SearchAsync(new PublicSearchInput { SpecialtyId = specialtyId, PlaceId = placeId, Page = page });

        return new PublicDoctorListDto
        {
            Specialty = ToDto(Name.Of(specialty), result.TotalCount),
            Place = place == null ? null : ToDto(Name.Of(place), result.TotalCount),
            Result = result,
            IsIndexable = result.TotalCount >= await GetMinDoctorsAsync(),
            Places = Count((await GetBranchesAsync()).Where(b => b.Specialty.Id == specialtyId), b => b.Markaz)
        };
    }

    public async Task<List<PublicListPageDto>> GetListPagesAsync()
    {
        var branches = await GetBranchesAsync();
        var minDoctors = await GetMinDoctorsAsync();

        return Count(branches, b => b.Specialty)
            .Where(s => s.DoctorCount >= minDoctors)
            .SelectMany(s => Count(branches.Where(b => b.Specialty.Id == s.Id), b => b.Markaz)
                .Where(m => m.DoctorCount >= minDoctors)
                .Select(m => new PublicListPageDto { SpecialtySlug = s.Slug, PlaceSlug = m.Slug })
                .Prepend(new PublicListPageDto { SpecialtySlug = s.Slug }))
            .ToList();
    }

    public Task<ContactLinksDto> GetContactLinksAsync()
    {
        return SettingManager.GetContactLinksAsync();
    }

    private Task<int> GetMinDoctorsAsync()
    {
        return SettingManager.GetSettingValueForApplicationAsync<int>(AppSettingNames.PublicMinDoctorsToIndex);
    }

    /// <summary>Eight queries for each doctor, which would make a list the most expensive page of the site.</summary>
    private async Task<Card> GetCardAsync(Doctor doctor)
    {
        var key = $"{doctor.Id}@{CultureInfo.CurrentUICulture.Name}";
        var cache = _cacheManager.GetCache<string, Card>(CardCacheName);
        var card = await cache.GetOrDefaultAsync(key);
        if (card == null)
        {
            card = new Card(await _finder.GetBookingStateAsync(doctor, Clock.Now), await GetPlacesAsync(doctor));
            await cache.SetAsync(key, card, absoluteExpireTime: new DateTimeOffset(Clock.Now.Add(CardCacheTime)));
        }

        return card;
    }

    private async Task<List<List<string>>> GetPlacesAsync(Doctor doctor)
    {
        List<int> geoUnitIds;
        // The rows of this doctor only: in their clinic, or without a clinic before payment
        using (CurrentUnitOfWork.SetTenantId(doctor.TenantId))
        using (CurrentUnitOfWork.DisableFilter(NabdaDataFilters.OwnerDoctor))
        {
            geoUnitIds = await _branches.GetAll()
                .Where(b => b.OwnerDoctorId == doctor.Id && b.IsPublished && b.IsActive)
                .OrderBy(b => b.Id)
                .Select(b => b.GeoUnitId)
                .ToListAsync();
        }

        var units = await WithParents(_geoUnits.GetAll()).Where(u => geoUnitIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id);

        return geoUnitIds.Distinct().Select(id => PublicNames.Places(units[id])).ToList();
    }

    private static IQueryable<GeoUnit> WithParents(IQueryable<GeoUnit> units)
    {
        return units.AsNoTracking().Include(u => u.Parent).ThenInclude(u => u.Parent).ThenInclude(u => u.Parent);
    }

    private async Task<List<BranchRow>> GetBranchesAsync()
    {
        const string key = "All";
        var cache = _cacheManager.GetCache<string, List<BranchRow>>(CacheName);
        var rows = await cache.GetOrDefaultAsync(key);
        if (rows == null)
        {
            rows = await ReadBranchesAsync();
            // Not GetAsync with a factory: that would keep the rows for as long as visitors come
            await cache.SetAsync(key, rows, absoluteExpireTime: new DateTimeOffset(Clock.Now.Add(CacheTime)));
        }

        return rows;
    }

    private async Task<List<BranchRow>> ReadBranchesAsync()
    {
        // The sitemap is no page, so nothing has begun one for it
        using var unitOfWork = UnitOfWorkManager.Begin();
        var branches = await _finder.GetPlacesAsync();
        var specialties = await _specialties.GetAll().AsNoTracking().ToDictionaryAsync(s => s.Id);
        var usedIds = branches.Select(b => b.GeoUnitId).Distinct().ToList();
        var units = await WithParents(_geoUnits.GetAll()).Where(u => usedIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id);
        await unitOfWork.CompleteAsync();

        return branches
            .Where(b => specialties.ContainsKey(b.SpecialtyId) && units.ContainsKey(b.GeoUnitId))
            .Select(b => new BranchRow(
                b.DoctorId,
                Name.Of(specialties[b.SpecialtyId]),
                Name.Of(Above(units[b.GeoUnitId], GeoLevel.Markaz)),
                Name.Of(Above(units[b.GeoUnitId], GeoLevel.Governorate))))
            .Where(b => b.Markaz != null && b.Governorate != null)
            .Distinct()
            .ToList();
    }

    /// <summary>The unit itself, or the one of this level that it is in.</summary>
    private static GeoUnit Above(GeoUnit unit, GeoLevel level)
    {
        while (unit != null && unit.Level != level)
        {
            unit = unit.Parent;
        }

        return unit;
    }

    /// <summary>A doctor with two branches in a place counts once.</summary>
    private static List<PublicListItemDto> Count(IEnumerable<BranchRow> branches, Func<BranchRow, Name> by)
    {
        return branches.GroupBy(by)
            .OrderBy(g => g.Key.SortOrder)
            .ThenBy(g => PublicNames.Pick(g.Key.NameAr, g.Key.NameEn), StringComparer.CurrentCulture)
            .ThenBy(g => g.Key.Id)
            .Select(g => ToDto(g.Key, g.Select(b => b.DoctorId).Distinct().Count()))
            .ToList();
    }

    private static PublicListItemDto ToDto(Name name, int doctorCount)
    {
        return new PublicListItemDto
        {
            Id = name.Id,
            Name = PublicNames.Pick(name.NameAr, name.NameEn),
            Slug = PublicSiteAddress.ListSlug(name.NameEn, name.Id),
            DoctorCount = doctorCount
        };
    }

    private record Card(PublicBookingState State, List<List<string>> Places);

    /// <summary>Cached for both languages, so the names are chosen later.</summary>
    private record BranchRow(int DoctorId, Name Specialty, Name Markaz, Name Governorate);

    private record Name(int Id, string NameAr, string NameEn, int SortOrder)
    {
        public static Name Of(Specialty specialty) => new(specialty.Id, specialty.NameAr, specialty.NameEn, specialty.SortOrder);

        public static Name Of(GeoUnit unit) => unit == null ? null : new(unit.Id, unit.NameAr, unit.NameEn, 0);
    }
}

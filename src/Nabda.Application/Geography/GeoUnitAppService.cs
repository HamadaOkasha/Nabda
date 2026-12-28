using Abp.Application.Services.Dto;
using Abp.Auditing;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Extensions;
using Abp.Linq.Extensions;
using Abp.Runtime.Caching;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Geography.Dto;
using Nabda.Text;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Geography;

[AbpAuthorize(PermissionNames.Platform_Geography)]
public class GeoUnitAppService : NabdaAppServiceBase, IGeoUnitAppService
{
    private readonly IRepository<GeoUnit> _geoUnits;
    private readonly GeoUnitManager _geoUnitManager;
    private readonly ICacheManager _cacheManager;

    public GeoUnitAppService(
        IRepository<GeoUnit> geoUnits,
        GeoUnitManager geoUnitManager,
        ICacheManager cacheManager)
    {
        _geoUnits = geoUnits;
        _geoUnitManager = geoUnitManager;
        _cacheManager = cacheManager;
    }

    public async Task<PagedResultDto<GeoUnitDto>> GetAllAsync(PagedGeoUnitRequestDto input)
    {
        var keyword = input.Keyword?.Trim().ToLower();
        var normalized = ArabicText.Normalize(input.Keyword);

        var query = _geoUnits.GetAll()
            .WhereIf(input.ParentId.HasValue, u => u.ParentId == input.ParentId)
            .WhereIf(input.Level.HasValue, u => u.Level == input.Level)
            .WhereIf(!keyword.IsNullOrEmpty(), u =>
                (normalized != "" && u.NormalizedName.Contains(normalized)) || u.NameEn.ToLower().Contains(keyword))
            .WhereIf(input.IsActive.HasValue, u => u.IsActive == input.IsActive);

        var totalCount = await query.CountAsync();
        var items = await query
            .OrderBy(u => u.Level).ThenBy(u => u.NameAr).ThenBy(u => u.Id)
            .PageBy(input)
            .ToListAsync();

        return new PagedResultDto<GeoUnitDto>(totalCount, items.Select(ToDto).ToList());
    }

    public async Task<GeoUnitDto> CreateAsync(CreateGeoUnitDto input)
    {
        return ToDto(await _geoUnitManager.CreateAsync(input.Level, input.ParentId, input.NameAr, input.NameEn));
    }

    public async Task<GeoUnitDto> UpdateAsync(UpdateGeoUnitDto input)
    {
        var geoUnit = await _geoUnits.GetAsync(input.Id);
        await _geoUnitManager.SetAsync(geoUnit, input.ParentId, input.NameAr, input.NameEn);
        return ToDto(geoUnit);
    }

    public async Task ActivateAsync(EntityDto input)
    {
        (await _geoUnits.GetAsync(input.Id)).IsActive = true;
    }

    public async Task DeactivateAsync(EntityDto input)
    {
        (await _geoUnits.GetAsync(input.Id)).IsActive = false;
    }

    public async Task DeleteAsync(EntityDto input)
    {
        await _geoUnitManager.DeleteAsync(await _geoUnits.GetAsync(input.Id));
    }

    [AbpAllowAnonymous]
    [DisableAuditing]
    public async Task<ListResultDto<PublicGeoUnitDto>> GetActiveChildrenAsync(GetActiveChildrenInput input)
    {
        var children = await GetVisibleAsync();

        return new ListResultDto<PublicGeoUnitDto>(
            children.TryGetValue(input.ParentId ?? 0, out var items) ? items : new List<PublicGeoUnitDto>());
    }

    /// <summary>The unit and all that it is in, the largest first. Empty if patients cannot see it now.</summary>
    [AbpAllowAnonymous]
    [DisableAuditing]
    public async Task<ListResultDto<PublicGeoUnitDto>> GetActivePathAsync(EntityDto input)
    {
        var children = await GetVisibleAsync();
        var parents = children
            .SelectMany(p => p.Value.Select(unit => (ParentId: p.Key, Unit: unit)))
            .ToDictionary(p => p.Unit.Id);
        var path = new List<PublicGeoUnitDto>();
        for (var id = input.Id; parents.TryGetValue(id, out var found); id = found.ParentId)
        {
            path.Insert(0, found.Unit);
        }

        return new ListResultDto<PublicGeoUnitDto>(path);
    }

    private Task<Dictionary<int, List<PublicGeoUnitDto>>> GetVisibleAsync()
    {
        return _cacheManager
            .GetCache<string, Dictionary<int, List<PublicGeoUnitDto>>>(GeoUnitCacheInvalidator.CacheName)
            .GetAsync("Visible", _ => GetVisibleByParentAsync());
    }

    /// <summary>
    /// The units that are active and whose ancestors are all active, by parent id (0 for none). The whole tree is
    /// one cache entry, so that unknown ids sent by visitors add nothing to the cache.
    /// </summary>
    private async Task<Dictionary<int, List<PublicGeoUnitDto>>> GetVisibleByParentAsync()
    {
        // A parent has a lower level than its children, so it is always seen first.
        var all = await _geoUnits.GetAll()
            .AsNoTracking()
            .OrderBy(u => u.Level).ThenBy(u => u.NameAr).ThenBy(u => u.Id)
            .ToListAsync();

        var visible = new HashSet<int>();
        var result = new Dictionary<int, List<PublicGeoUnitDto>>();
        foreach (var unit in all.Where(u => u.IsActive))
        {
            if (unit.ParentId != null && !visible.Contains(unit.ParentId.Value))
            {
                continue;
            }

            visible.Add(unit.Id);

            var parentId = unit.ParentId ?? 0;
            if (!result.TryGetValue(parentId, out var siblings))
            {
                result[parentId] = siblings = new List<PublicGeoUnitDto>();
            }

            siblings.Add(new PublicGeoUnitDto
            {
                Id = unit.Id,
                Level = unit.Level,
                NameAr = unit.NameAr,
                NameEn = unit.NameEn
            });
        }

        return result;
    }

    private static GeoUnitDto ToDto(GeoUnit unit)
    {
        return new GeoUnitDto
        {
            Id = unit.Id,
            ParentId = unit.ParentId,
            Level = unit.Level,
            Code = unit.Code,
            NameAr = unit.NameAr,
            NameEn = unit.NameEn,
            IsActive = unit.IsActive
        };
    }
}

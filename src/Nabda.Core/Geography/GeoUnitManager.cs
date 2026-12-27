using Abp.Dependency;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Text;
using System.Threading.Tasks;

namespace Nabda.Geography;

public class GeoUnitManager : DomainService
{
    private readonly IRepository<GeoUnit> _geoUnits;
    private readonly IIocManager _iocManager;

    public GeoUnitManager(IRepository<GeoUnit> geoUnits, IIocManager iocManager)
    {
        _geoUnits = geoUnits;
        _iocManager = iocManager;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    public async Task<GeoUnit> CreateAsync(GeoLevel level, int? parentId, string nameAr, string nameEn)
    {
        var geoUnit = new GeoUnit { Level = level };
        await SetAsync(geoUnit, parentId, nameAr, nameEn);
        await _geoUnits.InsertAndGetIdAsync(geoUnit);
        return geoUnit;
    }

    public async Task SetAsync(GeoUnit geoUnit, int? parentId, string nameAr, string nameEn)
    {
        var parent = parentId == null ? null : await _geoUnits.FirstOrDefaultAsync(parentId.Value);
        if ((parentId != null && parent == null) || !GeoUnit.IsValidParent(geoUnit.Level, parent?.Level))
        {
            throw new UserFriendlyException(L("GeoUnitParentInvalid"));
        }

        nameAr = nameAr.Trim();
        nameEn = nameEn.Trim();
        var normalized = ArabicText.Normalize(nameAr);
        if (normalized.Length == 0)
        {
            throw new UserFriendlyException(L("NameRequired"));
        }

        var lowerEn = nameEn.ToLower();
        if (await _geoUnits.GetAll().AnyAsync(u =>
                u.Id != geoUnit.Id && u.ParentId == parentId &&
                (u.NormalizedName == normalized || u.NameEn.ToLower() == lowerEn)))
        {
            throw new UserFriendlyException(L("GeoUnitNameAlreadyExists"));
        }

        geoUnit.ParentId = parentId;
        geoUnit.NameAr = nameAr;
        geoUnit.NameEn = nameEn;
        geoUnit.NormalizedName = normalized;
    }

    public async Task DeleteAsync(GeoUnit geoUnit)
    {
        if (await _geoUnits.GetAll().AnyAsync(u => u.ParentId == geoUnit.Id))
        {
            throw new UserFriendlyException(L("GeoUnitHasChildren"));
        }

        foreach (var usage in _iocManager.IocContainer.ResolveAll<IGeoUnitUsage>())
        {
            if (await usage.IsInUseAsync(geoUnit.Id))
            {
                throw new UserFriendlyException(L("GeoUnitInUse"));
            }
        }

        await _geoUnits.DeleteAsync(geoUnit);
    }
}

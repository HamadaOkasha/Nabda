using Abp.Dependency;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Locking;
using Nabda.Text;
using System;
using System.Threading.Tasks;

namespace Nabda.Geography;

public class GeoUnitManager : DomainService
{
    private readonly IRepository<GeoUnit> _geoUnits;
    private readonly IIocManager _iocManager;
    private readonly IAppLock _appLock;

    public GeoUnitManager(IRepository<GeoUnit> geoUnits, IIocManager iocManager, IAppLock appLock)
    {
        _appLock = appLock;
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
        var parent = parentId == null ? null : await LockForUseAsync(parentId.Value);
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

    /// <summary>
    /// Reads a unit that a new or changed row is going to refer to, and keeps it from being deleted until the
    /// transaction ends.
    /// </summary>
    /// <returns>Null if there is no such unit.</returns>
    public async Task<GeoUnit> LockForUseAsync(int geoUnitId)
    {
        await LockAsync(_appLock.AcquireSharedAsync(AppLockNames.GeoUnit(geoUnitId)));

        return await _geoUnits.GetAll().AsNoTracking().FirstOrDefaultAsync(u => u.Id == geoUnitId);
    }

    /// <summary>Whether no unit above this one has been deactivated.</summary>
    public async Task<bool> HasActiveAncestorsAsync(GeoUnit geoUnit)
    {
        for (var parentId = geoUnit.ParentId; parentId != null;)
        {
            var parent = await _geoUnits.GetAll().AsNoTracking().FirstOrDefaultAsync(u => u.Id == parentId);
            if (parent?.IsActive != true)
            {
                return false;
            }

            parentId = parent.ParentId;
        }

        return true;
    }

    public async Task DeleteAsync(GeoUnit geoUnit)
    {
        // A unit must not come into use between the checks and the deletion
        await LockAsync(_appLock.AcquireAsync(AppLockNames.GeoUnit(geoUnit.Id)));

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

    private async Task LockAsync(Task acquisition)
    {
        try
        {
            await acquisition;
        }
        catch (TimeoutException)
        {
            throw new UserFriendlyException(L("BookingTryAgain"));
        }
    }
}

using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Microsoft.EntityFrameworkCore;
using Nabda.Data;
using Nabda.Geography;
using System.Threading.Tasks;

namespace Nabda.Branches;

/// <summary>A geographic unit is in use while any doctor or clinic has a branch in it.</summary>
public class BranchGeoUnitUsage : IGeoUnitUsage
{
    private readonly IRepository<Branch> _branches;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public BranchGeoUnitUsage(IRepository<Branch> branches, IUnitOfWorkManager unitOfWorkManager)
    {
        _branches = branches;
        _unitOfWorkManager = unitOfWorkManager;
    }

    public async Task<bool> IsInUseAsync(int geoUnitId)
    {
        // Geography belongs to platform staff, who see nobody's branches. Only the yes or no leaves this method.
        using (_unitOfWorkManager.Current.DisableFilter(NabdaDataFilters.OwnerDoctor, AbpDataFilters.MayHaveTenant))
        {
            return await _branches.GetAll().AnyAsync(b => b.GeoUnitId == geoUnitId);
        }
    }
}

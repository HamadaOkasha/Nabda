using Abp.Dependency;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Microsoft.EntityFrameworkCore;
using Nabda.Data;
using Nabda.Doctors;
using System.Threading.Tasks;

namespace Nabda.Branches;

/// <summary>
/// Platform staff and a doctor's own account ask too, without the clinic, so only the doctor's ID tells whose branches
/// these are.
/// </summary>
public class PublishedBranchCheck : IPublishedBranchCheck, ITransientDependency
{
    private readonly IRepository<Branch> _branches;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public PublishedBranchCheck(IRepository<Branch> branches, IUnitOfWorkManager unitOfWorkManager)
    {
        _branches = branches;
        _unitOfWorkManager = unitOfWorkManager;
    }

    public async Task<bool> HasPublishedBranchAsync(int doctorId)
    {
        // Only the yes or no leaves this method
        using (_unitOfWorkManager.Current.DisableFilter(NabdaDataFilters.OwnerDoctor, AbpDataFilters.MayHaveTenant))
        {
            return await _branches.GetAll().AnyAsync(b => b.OwnerDoctorId == doctorId && b.IsPublished && b.IsActive);
        }
    }
}

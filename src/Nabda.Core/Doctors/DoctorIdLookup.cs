using Abp.Dependency;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Users;
using Nabda.Data;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Doctors;

/// <summary>Finds the doctor profile of an account, for the doctor ID in the login token.</summary>
public class DoctorIdLookup : IDoctorIdLookup, ITransientDependency
{
    private readonly IRepository<Doctor> _doctors;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public DoctorIdLookup(IRepository<Doctor> doctors, IUnitOfWorkManager unitOfWorkManager)
    {
        _doctors = doctors;
        _unitOfWorkManager = unitOfWorkManager;
    }

    /// <returns>Null when the account has no doctor profile.</returns>
    [UnitOfWork]
    public virtual async Task<int?> FindAsync(User user)
    {
        // Platform data is in the host database, also for a user of a clinic.
        using (_unitOfWorkManager.Current.SetTenantId(null))
        {
            return await _doctors.GetAll()
                .Where(d => d.UserId == user.Id)
                .Select(d => (int?)d.Id)
                .FirstOrDefaultAsync();
        }
    }
}

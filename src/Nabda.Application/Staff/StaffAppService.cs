using Abp.Application.Features;
using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.Runtime.Session;
using Abp.Timing;
using Nabda.Authorization;
using Nabda.Authorization.Users;
using Nabda.Doctors;
using Nabda.Features;
using Nabda.Staff.Dto;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Staff;

/// <summary>The receptionists of a clinic, managed by its doctor.</summary>
[AbpAuthorize(PermissionNames.Clinic_Staff)]
public class StaffAppService : NabdaAppServiceBase, IStaffAppService
{
    private readonly StaffManager _staffManager;
    private readonly DoctorAccess _doctorAccess;
    private readonly IFeatureChecker _featureChecker;

    public StaffAppService(StaffManager staffManager, DoctorAccess doctorAccess, IFeatureChecker featureChecker)
    {
        _staffManager = staffManager;
        _doctorAccess = doctorAccess;
        _featureChecker = featureChecker;
    }

    public async Task<StaffListDto> GetAllAsync()
    {
        var permissions = await _staffManager.GetPermissionsAsync();
        var items = (await _staffManager.GetAllAsync()).Select(u => ToDto(u, permissions[u.Id].ToList())).ToList();

        return new StaffListDto
        {
            Items = items,
            MaxActive = int.Parse(await _featureChecker.GetValueAsync(
                AbpSession.GetTenantId(), NabdaFeatures.MaxReceptionists)),
            GrantablePermissions = StaffPermissions.Grantable
        };
    }

    public async Task<StaffDto> CreateAsync(CreateStaffInput input)
    {
        await CheckForChangeAsync();
        var user = await _staffManager.CreateAsync(input.Name, input.PhoneNumber, input.Password);
        await _staffManager.SetPermissionsAsync(user, input.Permissions);
        await CurrentUnitOfWork.SaveChangesAsync();

        // The cache has the old permissions until this transaction ends
        return ToDto(user, input.Permissions.Distinct().ToList());
    }

    public async Task<StaffDto> UpdateAsync(UpdateStaffInput input)
    {
        await CheckForChangeAsync();
        var user = await _staffManager.GetForChangeAsync(input.Id);
        _staffManager.SetName(user, input.Name);
        await _staffManager.SetPermissionsAsync(user, input.Permissions);
        await CurrentUnitOfWork.SaveChangesAsync();

        // The cache has the old permissions until this transaction ends
        return ToDto(user, input.Permissions.Distinct().ToList());
    }

    public async Task SetPasswordAsync(SetStaffPasswordInput input)
    {
        await CheckForChangeAsync();
        await _staffManager.SetPasswordAsync(await _staffManager.GetForChangeAsync(input.Id), input.NewPassword);
    }

    public async Task ActivateAsync(EntityDto<long> input)
    {
        await CheckForChangeAsync();
        await _staffManager.ActivateAsync(await _staffManager.GetForChangeAsync(input.Id));
    }

    public async Task DeactivateAsync(EntityDto<long> input)
    {
        await CheckForChangeAsync();
        await _staffManager.DeactivateAsync(await _staffManager.GetForChangeAsync(input.Id));
    }

    public async Task UnlockAsync(EntityDto<long> input)
    {
        await CheckForChangeAsync();
        _staffManager.EndLockout(await _staffManager.GetForChangeAsync(input.Id));
    }

    public async Task DeleteAsync(EntityDto<long> input)
    {
        await CheckForChangeAsync();
        await _staffManager.DeleteAsync(await _staffManager.GetForChangeAsync(input.Id));
    }

    // Also refuses a suspended clinic
    private Task CheckForChangeAsync() => _doctorAccess.CheckForChangeAsync(PermissionNames.Clinic_Staff);

    private static StaffDto ToDto(User user, List<string> permissions)
    {
        return new StaffDto
        {
            Id = user.Id,
            Name = user.Name,
            PhoneNumber = user.PhoneNumber,
            IsActive = user.IsActive,
            IsLocked = user.IsLockoutEnabled && user.LockoutEndDateUtc > Clock.Now,
            Permissions = permissions
        };
    }
}

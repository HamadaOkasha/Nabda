using Abp.Authorization;
using Abp.Authorization.Users;
using Abp.Configuration;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.Organizations;
using Abp.Threading;
using Microsoft.EntityFrameworkCore;
using Abp.Runtime.Caching;
using Nabda.Authorization.Roles;
using Nabda.MultiTenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nabda.Authorization.Users;

/// <summary>
/// ABP grants permissions without looking at whether the account may still be used. Every permission check of ABP ends
/// in <see cref="IsGrantedAsync(long, Permission)"/> or <see cref="IsGranted(long, Permission)"/>, so both refuse an
/// account that is disabled or deleted.
/// </summary>
public class UserManager : AbpUserManager<Role, User>
{
    /// <summary>Entries leave when the account is saved, and after a minute for what another server saved.</summary>
    public const string ActiveCacheName = "Nabda.ActiveUsers";

    /// <summary>The same for clinics.</summary>
    public const string ActiveTenantCacheName = "Nabda.ActiveTenants";

    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly ICacheManager _cacheManager;
    private readonly IRepository<Tenant> _tenants;

    public UserManager(
      RoleManager roleManager,
      UserStore store,
      IOptions<IdentityOptions> optionsAccessor,
      IPasswordHasher<User> passwordHasher,
      IEnumerable<IUserValidator<User>> userValidators,
      IEnumerable<IPasswordValidator<User>> passwordValidators,
      ILookupNormalizer keyNormalizer,
      IdentityErrorDescriber errors,
      IServiceProvider services,
      ILogger<UserManager<User>> logger,
      IPermissionManager permissionManager,
      IUnitOfWorkManager unitOfWorkManager,
      ICacheManager cacheManager,
      IRepository<OrganizationUnit, long> organizationUnitRepository,
      IRepository<UserOrganizationUnit, long> userOrganizationUnitRepository,
      IOrganizationUnitSettings organizationUnitSettings,
      ISettingManager settingManager,
      IRepository<UserLogin, long> userLoginRepository,
      IRepository<Tenant> tenants)
      : base(
          roleManager,
          store,
          optionsAccessor,
          passwordHasher,
          userValidators,
          passwordValidators,
          keyNormalizer,
          errors,
          services,
          logger,
          permissionManager,
          unitOfWorkManager,
          cacheManager,
          organizationUnitRepository,
          userOrganizationUnitRepository,
          organizationUnitSettings,
          settingManager,
          userLoginRepository)
    {
        _unitOfWorkManager = unitOfWorkManager;
        _cacheManager = cacheManager;
        _tenants = tenants;
    }

    public static string ActiveCacheKey(long userId, int? tenantId) => $"{userId}@{tenantId ?? 0}";

    /// <summary>Whether the account exists and may be used, and its clinic too, from the cache.</summary>
    public virtual async Task<bool> IsActiveAsync(long userId, int? tenantId)
    {
        if (tenantId != null && !await _cacheManager.GetCache<int, bool>(ActiveTenantCacheName)
            .GetAsync(tenantId.Value, ReadIsTenantActiveAsync))
        {
            return false;
        }

        return await _cacheManager.GetCache<string, bool>(ActiveCacheName)
            .GetAsync(ActiveCacheKey(userId, tenantId), _ => ReadIsActiveAsync(userId, tenantId));
    }

    public override async Task<bool> IsGrantedAsync(long userId, Permission permission)
    {
        return await IsActiveAsync(userId, CurrentTenantId) && await base.IsGrantedAsync(userId, permission);
    }

    public override bool IsGranted(long userId, Permission permission)
    {
        var tenantId = CurrentTenantId;

        return AsyncHelper.RunSync(() => IsActiveAsync(userId, tenantId)) && base.IsGranted(userId, permission);
    }

    // The tenant in whose accounts ABP looks for the user
    private int? CurrentTenantId =>
        _unitOfWorkManager.Current != null ? _unitOfWorkManager.Current.GetTenantId() : AbpSession.TenantId;

    private Task<bool> ReadIsTenantActiveAsync(int tenantId)
    {
        return _unitOfWorkManager.WithUnitOfWorkAsync(async () =>
        {
            using (_unitOfWorkManager.Current.SetTenantId(null))
            {
                return await _tenants.CountAsync(t => t.Id == tenantId && t.IsActive) > 0;
            }
        });
    }

    private Task<bool> ReadIsActiveAsync(long userId, int? tenantId)
    {
        return _unitOfWorkManager.WithUnitOfWorkAsync(async () =>
        {
            using (_unitOfWorkManager.Current.SetTenantId(tenantId))
            {
                return await Users.CountAsync(u => u.Id == userId && u.IsActive && !u.IsDeleted) > 0;
            }
        });
    }
}

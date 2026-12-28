using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Extensions;
using Abp.IdentityFramework;
using Abp.Linq.Extensions;
using Abp.Runtime.Session;
using Abp.UI;
using Nabda.Authorization;
using Nabda.Authorization.Login;
using Nabda.Authorization.Roles;
using Nabda.Authorization.Users;
using Nabda.Locking;
using Nabda.Roles.Dto;
using Nabda.Users.Dto;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Dynamic.Core;
using System.Threading.Tasks;

namespace Nabda.Users;

[AbpAuthorize(PermissionNames.Pages_Users)]
public class UserAppService : AsyncCrudAppService<User, UserDto, long, PagedUserResultRequestDto, CreateUserDto, UserDto>, IUserAppService
{
    private readonly UserManager _userManager;
    private readonly RoleManager _roleManager;
    private readonly IRepository<Role> _roleRepository;
    private readonly IAbpSession _abpSession;
    private readonly LogInManager _logInManager;
    private readonly RefreshTokenManager _refreshTokenManager;
    private readonly IAppLock _appLock;
    private readonly StaffGrantGuard _guard;

    public UserAppService(
        IRepository<User, long> repository,
        UserManager userManager,
        RoleManager roleManager,
        IRepository<Role> roleRepository,
        IAbpSession abpSession,
        LogInManager logInManager,
        RefreshTokenManager refreshTokenManager,
        IAppLock appLock,
        StaffGrantGuard guard)
        : base(repository)
    {
        _userManager = userManager;
        _roleManager = roleManager;
        _roleRepository = roleRepository;
        _abpSession = abpSession;
        _logInManager = logInManager;
        _refreshTokenManager = refreshTokenManager;
        _appLock = appLock;
        _guard = guard;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    public override async Task<UserDto> CreateAsync(CreateUserDto input)
    {
        CheckCreatePermission();
        await _guard.CheckRolesAsync(null, input.RoleNames ?? []);

        var user = ObjectMapper.Map<User>(input);

        user.TenantId = AbpSession.TenantId;
        user.UserType = user.TenantId == null ? UserType.PlatformStaff : UserType.Doctor;
        user.IsEmailConfirmed = true;

        await _userManager.InitializeOptionsAsync(AbpSession.TenantId);

        CheckErrors(await _userManager.CreateAsync(user, input.Password));

        if (input.RoleNames != null)
        {
            CheckErrors(await _userManager.SetRolesAsync(user, input.RoleNames));
        }

        CurrentUnitOfWork.SaveChanges();

        return MapToEntityDto(user);
    }

    public override async Task<UserDto> UpdateAsync(UserDto input)
    {
        CheckUpdatePermission();

        var user = await GetEntityByIdAsync(input.Id);
        await _guard.CheckAccountAsync(user);
        if (input.RoleNames != null)
        {
            await _guard.CheckRolesAsync(user, input.RoleNames);
        }

        if (input.IsActive != user.IsActive)
        {
            await PermissionChecker.AuthorizeAsync(PermissionNames.Pages_Users_Activation);
        }

        if (!input.IsActive)
        {
            await _guard.CheckNotLastAdminAsync(user);
            await EndSessionsAsync(user);
        }

        MapToEntity(input, user);

        CheckErrors(await _userManager.UpdateAsync(user));

        if (input.RoleNames != null)
        {
            CheckErrors(await _userManager.SetRolesAsync(user, input.RoleNames));
        }

        return await GetAsync(input);
    }

    public override async Task DeleteAsync(EntityDto<long> input)
    {
        var user = await GetEntityByIdAsync(input.Id);
        await _guard.CheckAccountAsync(user);
        await _guard.CheckNotLastAdminAsync(user);
        await _refreshTokenManager.RevokeAllForUserAsync(user.Id, RefreshTokenRevokeReason.UserInactive);
        await _userManager.DeleteAsync(user);
    }

    [AbpAuthorize(PermissionNames.Pages_Users_Activation)]
    public async Task Activate(EntityDto<long> user)
    {
        var entity = await GetEntityByIdAsync(user.Id);
        await _guard.CheckAccountAsync(entity);
        entity.IsActive = true;
    }

    [AbpAuthorize(PermissionNames.Pages_Users_Activation)]
    public async Task DeActivate(EntityDto<long> user)
    {
        var entity = await GetEntityByIdAsync(user.Id);
        await _guard.CheckAccountAsync(entity);
        await _guard.CheckNotLastAdminAsync(entity);
        await EndSessionsAsync(entity);
        entity.IsActive = false;
    }

    /// <summary>For good: the new stamp keeps them ended when the user is activated again.</summary>
    private async Task EndSessionsAsync(User user)
    {
        await _refreshTokenManager.RevokeAllForUserAsync(user.Id, RefreshTokenRevokeReason.UserInactive);
        CheckErrors(await _userManager.UpdateSecurityStampAsync(user));
    }

    /// <summary>
    /// Ends the lockout after too many wrong passwords. Only platform staff hold the permission of this class,
    /// so it reaches the accounts of clinics too, which have no administrator of their own for it.
    /// </summary>
    public async Task Unlock(UnlockUserDto input)
    {
        if (input.TenantId == null)
        {
            await _guard.CheckAccountAsync(await _userManager.GetUserByIdAsync(input.UserId));
        }

        using (CurrentUnitOfWork.SetTenantId(input.TenantId))
        {
            await _appLock.AcquireAsync(PasswordLoginManager.GetAccountLockName(input.UserId));

            var user = await _userManager.GetUserByIdAsync(input.UserId);
            user.AccessFailedCount = 0;
            user.LockoutEndDateUtc = null;
            await CurrentUnitOfWork.SaveChangesAsync();
        }
    }

    public async Task<ListResultDto<RoleDto>> GetRoles()
    {
        var roles = await _roleRepository.GetAllListAsync();
        return new ListResultDto<RoleDto>(ObjectMapper.Map<List<RoleDto>>(roles));
    }

    protected override User MapToEntity(CreateUserDto createInput)
    {
        var user = ObjectMapper.Map<User>(createInput);
        user.SetNormalizedNames();
        return user;
    }

    protected override void MapToEntity(UserDto input, User user)
    {
        ObjectMapper.Map(input, user);
        user.SetNormalizedNames();
    }

    protected override UserDto MapToEntityDto(User user)
    {
        var roleIds = user.Roles.Select(x => x.RoleId).ToArray();

        var roles = _roleManager.Roles.Where(r => roleIds.Contains(r.Id)).Select(r => r.NormalizedName);

        var userDto = base.MapToEntityDto(user);
        userDto.RoleNames = roles.ToArray();

        return userDto;
    }

    protected override IQueryable<User> CreateFilteredQuery(PagedUserResultRequestDto input)
    {
        return ManageableUsers()
            .WhereIf(!input.Keyword.IsNullOrWhiteSpace(), x => x.UserName.Contains(input.Keyword) || x.Name.Contains(input.Keyword) || x.EmailAddress.Contains(input.Keyword))
            .WhereIf(input.RoleId.HasValue, x => x.Roles.Any(r => r.RoleId == input.RoleId))
            .WhereIf(input.IsActive.HasValue, x => x.IsActive == input.IsActive);
    }

    /// <summary>
    /// The users this session may manage: without a tenant, platform staff only, as applicants and patients are not
    /// managed here. Every list and every user id goes through this query.
    /// </summary>
    private IQueryable<User> ManageableUsers()
    {
        return Repository.GetAllIncluding(x => x.Roles)
            .WhereIf(AbpSession.TenantId == null, x => x.UserType == UserType.PlatformStaff);
    }

    protected override async Task<User> GetEntityByIdAsync(long id)
    {
        var user = await ManageableUsers().FirstOrDefaultAsync(x => x.Id == id);

        if (user == null)
        {
            throw new EntityNotFoundException(typeof(User), id);
        }

        return user;
    }

    protected override IQueryable<User> ApplySorting(IQueryable<User> query, PagedUserResultRequestDto input)
    {
        return query.OrderBy(input.Sorting);
    }

    protected virtual void CheckErrors(IdentityResult identityResult)
    {
        identityResult.CheckErrors(LocalizationManager);
    }

    public async Task<bool> ResetPassword(ResetPasswordDto input)
    {
        if (_abpSession.UserId == null)
        {
            throw new UserFriendlyException(L("LogInToResetPassword"));
        }

        // First, so that nobody else can try passwords here
        var currentUser = await _userManager.GetUserByIdAsync(_abpSession.GetUserId());
        var roles = await _userManager.GetRolesAsync(currentUser);
        if (!roles.Contains(StaticRoleNames.Host.Admin))
        {
            throw new UserFriendlyException(L("OnlyAdminsCanResetPasswords"));
        }

        var loginAsync = await _logInManager.LoginAsync(currentUser.UserName, input.AdminPassword, shouldLockout: true);
        if (loginAsync.Result != AbpLoginResultType.Success)
        {
            throw new UserFriendlyException(L("IncorrectAdminPassword"));
        }

        if (currentUser.IsDeleted || !currentUser.IsActive)
        {
            return false;
        }

        var user = await GetEntityByIdAsync(input.UserId);
        await _refreshTokenManager.RevokeAllForUserAsync(user.Id, RefreshTokenRevokeReason.PasswordChanged);
        await _userManager.InitializeOptionsAsync(AbpSession.TenantId);
        CheckErrors(await _userManager.ChangePasswordAsync(user, input.NewPassword));
        await CurrentUnitOfWork.SaveChangesAsync();

        return true;
    }
}


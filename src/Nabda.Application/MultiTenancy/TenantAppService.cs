using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Extensions;
using Abp.IdentityFramework;
using Abp.Linq.Extensions;
using Abp.Runtime.Validation;
using Abp.UI;
using Nabda.Authorization;
using Nabda.Authorization.Login;
using Nabda.Authorization.Roles;
using Nabda.Authorization.Users;
using Nabda.Editions;
using Nabda.MultiTenancy.Dto;
using Nabda.Validation;
using Microsoft.AspNetCore.Identity;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Linq.Dynamic.Core;
using System.Threading.Tasks;

namespace Nabda.MultiTenancy;

[AbpAuthorize(PermissionNames.Pages_Tenants)]
public class TenantAppService : AsyncCrudAppService<Tenant, TenantDto, int, PagedTenantResultRequestDto, CreateTenantDto, TenantDto>, ITenantAppService
{
    private readonly TenantManager _tenantManager;
    private readonly EditionManager _editionManager;
    private readonly UserManager _userManager;
    private readonly RoleManager _roleManager;
    private readonly RefreshTokenManager _refreshTokenManager;

    public TenantAppService(
        IRepository<Tenant, int> repository,
        TenantManager tenantManager,
        EditionManager editionManager,
        UserManager userManager,
        RoleManager roleManager,
        RefreshTokenManager refreshTokenManager)
        : base(repository)
    {
        _tenantManager = tenantManager;
        _editionManager = editionManager;
        _userManager = userManager;
        _roleManager = roleManager;
        _refreshTokenManager = refreshTokenManager;

        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    public override async Task<TenantDto> CreateAsync(CreateTenantDto input)
    {
        CheckCreatePermission();

        // Without a phone number the clinic's admin could never sign in
        if (!PhoneNumbers.TryNormalize(input.AdminPhoneNumber, out var adminPhoneNumber))
        {
            throw new AbpValidationException(L("InvalidPhoneNumber"),
                [new ValidationResult(L("InvalidPhoneNumber"), [nameof(input.AdminPhoneNumber)])]);
        }

        // Create tenant
        var tenant = ObjectMapper.Map<Tenant>(input);

        var defaultEdition = await _editionManager.FindByNameAsync(EditionManager.DefaultEditionName);
        if (defaultEdition != null)
        {
            tenant.EditionId = defaultEdition.Id;
        }

        await _tenantManager.CreateAsync(tenant);
        await CurrentUnitOfWork.SaveChangesAsync(); // To get new tenant's id.

        // We are working entities of new tenant, so changing tenant filter
        using (CurrentUnitOfWork.SetTenantId(tenant.Id))
        {
            // Create static roles for new tenant
            CheckErrors(await _roleManager.CreateStaticRoles(tenant.Id));

            await CurrentUnitOfWork.SaveChangesAsync(); // To get static role ids

            // Create admin user for the tenant
            var adminUser = User.CreateTenantAdminUser(tenant.Id, input.AdminEmailAddress);
            adminUser.PhoneNumber = adminPhoneNumber;
            await _userManager.InitializeOptionsAsync(tenant.Id);
            CheckErrors(await _userManager.CreateAsync(adminUser, input.AdminPassword));
            await CurrentUnitOfWork.SaveChangesAsync(); // To get admin user's id

            // The first user of a clinic is its doctor
            CheckErrors(await _userManager.AddToRoleAsync(adminUser, StaticRoleNames.Tenants.Doctor));
            await CurrentUnitOfWork.SaveChangesAsync();
        }

        return MapToEntityDto(tenant);
    }

    public override async Task<TenantDto> UpdateAsync(TenantDto input)
    {
        CheckUpdatePermission();

        if (!input.IsActive)
        {
            await _refreshTokenManager.RevokeAllForTenantAsync(input.Id, RefreshTokenRevokeReason.TenantInactive);
        }

        return await base.UpdateAsync(input);
    }

    protected override IQueryable<Tenant> CreateFilteredQuery(PagedTenantResultRequestDto input)
    {
        return Repository.GetAll()
            .WhereIf(!input.Keyword.IsNullOrWhiteSpace(), x => x.TenancyName.Contains(input.Keyword) || x.Name.Contains(input.Keyword))
            .WhereIf(input.IsActive.HasValue, x => x.IsActive == input.IsActive);
    }

    protected override IQueryable<Tenant> ApplySorting(IQueryable<Tenant> query, PagedTenantResultRequestDto input)
    {
        return query.OrderBy(input.Sorting);
    }

    protected override void MapToEntity(TenantDto updateInput, Tenant entity)
    {
        // Manually mapped since TenantDto contains non-editable properties too.
        entity.Name = updateInput.Name;
        entity.TenancyName = updateInput.TenancyName;
        entity.IsActive = updateInput.IsActive;
    }

    public override async Task DeleteAsync(EntityDto<int> input)
    {
        CheckDeletePermission();

        var tenant = await _tenantManager.GetByIdAsync(input.Id);
        if (tenant.DoctorApplicationId != null)
        {
            throw new UserFriendlyException(L("ClinicCannotBeDeleted"));
        }

        await _refreshTokenManager.RevokeAllForTenantAsync(tenant.Id, RefreshTokenRevokeReason.TenantInactive);
        await _tenantManager.DeleteAsync(tenant);
    }

    private void CheckErrors(IdentityResult identityResult)
    {
        identityResult.CheckErrors(LocalizationManager);
    }
}


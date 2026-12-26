using Nabda.Authorization.Accounts.Dto;
using System.Threading.Tasks;
using Abp.Authorization;

namespace Nabda.Authorization.Accounts;

public class AccountAppService : NabdaAppServiceBase, IAccountAppService
{
    [AbpAllowAnonymous]
    public async Task<IsTenantAvailableOutput> IsTenantAvailable(IsTenantAvailableInput input)
    {
        var tenant = await TenantManager.FindByTenancyNameAsync(input.TenancyName);
        if (tenant == null)
        {
            return new IsTenantAvailableOutput(TenantAvailabilityState.NotFound);
        }

        if (!tenant.IsActive)
        {
            return new IsTenantAvailableOutput(TenantAvailabilityState.InActive);
        }

        return new IsTenantAvailableOutput(TenantAvailabilityState.Available, tenant.Id);
    }
}

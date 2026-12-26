using Abp.Application.Services;
using Nabda.Authorization.Accounts.Dto;
using System.Threading.Tasks;

namespace Nabda.Authorization.Accounts;

public interface IAccountAppService : IApplicationService
{
    Task<IsTenantAvailableOutput> IsTenantAvailable(IsTenantAvailableInput input);

    Task<RegisterOutput> Register(RegisterInput input);
}

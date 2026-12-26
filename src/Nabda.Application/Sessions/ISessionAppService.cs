using Abp.Application.Services;
using Nabda.Sessions.Dto;
using System.Threading.Tasks;

namespace Nabda.Sessions;

public interface ISessionAppService : IApplicationService
{
    Task<GetCurrentLoginInformationsOutput> GetCurrentLoginInformations();
}

using Abp.Application.Services;
using Nabda.Monitoring.Dto;
using System.Threading.Tasks;

namespace Nabda.Monitoring;

public interface ISystemStatusAppService : IApplicationService
{
    Task<SystemStatusDto> GetAsync();

    Task RetryFailedAsync();
}

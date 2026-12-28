using Abp.Application.Services;
using Nabda.Reports.Dto;
using System.Threading.Tasks;

namespace Nabda.Reports;

public interface IPlatformDashboardAppService : IApplicationService
{
    Task<PlatformDashboardDto> GetAsync();
}

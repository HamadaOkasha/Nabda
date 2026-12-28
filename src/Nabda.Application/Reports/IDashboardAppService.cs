using Abp.Application.Services;
using Nabda.Reports.Dto;
using System.Threading.Tasks;

namespace Nabda.Reports;

public interface IDashboardAppService : IApplicationService
{
    Task<ClinicDashboardDto> GetClinicAsync();
}

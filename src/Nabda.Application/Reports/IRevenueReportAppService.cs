using Abp.Application.Services;
using Nabda.Reports.Dto;
using System.Threading.Tasks;

namespace Nabda.Reports;

public interface IRevenueReportAppService : IApplicationService
{
    Task<RevenueReportDto> GetAsync(GetRevenueInput input);
}

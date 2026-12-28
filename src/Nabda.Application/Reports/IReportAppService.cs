using Abp.Application.Services;
using Nabda.Reports.Dto;
using System.Threading.Tasks;

namespace Nabda.Reports;

public interface IReportAppService : IApplicationService
{
    Task<MonthlyReportDto> GetMonthAsync(GetMonthlyReportDto input);
}

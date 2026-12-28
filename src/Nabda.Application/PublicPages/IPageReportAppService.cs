using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.PublicPages.Dto;
using System.Threading.Tasks;

namespace Nabda.PublicPages;

public interface IPageReportAppService : IApplicationService
{
    Task<PagedResultDto<ReportedDoctorDto>> GetAllAsync(GetPageReportsInput input);

    Task CloseAsync(ClosePageReportsInput input);
}

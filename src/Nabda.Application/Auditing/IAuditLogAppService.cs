using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Auditing.Dto;
using System.Threading.Tasks;

namespace Nabda.Auditing;

public interface IAuditLogAppService : IApplicationService
{
    Task<PagedResultDto<StaffActionDto>> GetStaffActionsAsync(GetAuditLogsInput input);

    Task<PagedResultDto<FileAccessDto>> GetFileAccessAsync(GetAuditLogsInput input);
}

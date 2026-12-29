using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Offline.Dto;
using System.Threading.Tasks;

namespace Nabda.Offline;

public interface ISyncConflictAppService : IApplicationService
{
    Task<PagedResultDto<SyncConflictDto>> GetAllAsync(GetSyncConflictsDto input);

    Task<SyncConflictDetailsDto> GetAsync(EntityDto<long> input);

    Task<ConflictsAppliedDto> ApplyAsync(ApplySyncConflictDto input);

    Task<ConflictsAppliedDto> AdmitAsync(EntityDto<long> input);

    Task DismissAsync(DismissSyncConflictDto input);
}

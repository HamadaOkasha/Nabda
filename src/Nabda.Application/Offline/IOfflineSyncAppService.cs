using Abp.Application.Services;
using Nabda.Offline.Dto;
using System.Threading.Tasks;

namespace Nabda.Offline;

public interface IOfflineSyncAppService : IApplicationService
{
    Task<OfflinePackageDto> DownloadPackageAsync(DeviceProofDto input);

    Task<PushResultDto> PushOperationsAsync(PushOperationsDto input);
}

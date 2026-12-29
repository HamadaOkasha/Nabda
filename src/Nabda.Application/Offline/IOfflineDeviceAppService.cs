using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Offline.Dto;
using System.Threading.Tasks;

namespace Nabda.Offline;

public interface IOfflineDeviceAppService : IApplicationService
{
    ChallengeDto GetChallenge();

    Task<DeviceCheckDto> CheckDeviceAsync(CheckDeviceDto input);

    Task<DeviceStateDto> RegisterAsync(RegisterDeviceDto input);

    Task<DeviceStateDto> ContactAsync(DeviceContactDto input);

    Task<RecoveryKeyDto> RecoverKeyAsync(RecoverKeyDto input);

    Task ReleaseAsync(DeviceProofDto input);

    Task<ListResultDto<DeviceDto>> GetAllAsync();

    Task ApproveAsync(ApproveDeviceDto input);

    Task StopWaitingAsync(EntityDto<long> input);

    Task RevokeAsync(EntityDto<long> input);
}

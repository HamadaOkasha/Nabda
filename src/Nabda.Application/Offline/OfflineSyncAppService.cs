using Abp.Auditing;
using Abp.Authorization;
using Abp.Domain.Uow;
using Abp.Runtime.Session;
using Abp.Timing;
using Nabda.Bookings;
using Nabda.Offline.Dto;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nabda.Offline;

/// <summary>What a registered browser takes with it, and what it brings back.</summary>
/// <remarks>
/// Without a permission of its own: the package has what the user may see, and each operation is checked by itself, so that
/// the work of someone who has lost a permission meanwhile still arrives, for others to decide about.
/// </remarks>
[AbpAuthorize]
[DisableAuditing]
public class OfflineSyncAppService : NabdaAppServiceBase, IOfflineSyncAppService
{
    private readonly DeviceManager _devices;
    private readonly OfflinePackages _packages;
    private readonly OfflineSync _sync;
    private readonly BookingTransaction _transaction;

    public OfflineSyncAppService(
        DeviceManager devices, OfflinePackages packages, OfflineSync sync, BookingTransaction transaction)
    {
        _devices = devices;
        _packages = packages;
        _sync = sync;
        _transaction = transaction;
    }

    /// <summary>POST, so that no cache keeps it.</summary>
    public async Task<OfflinePackageDto> DownloadPackageAsync(DeviceProofDto input)
    {
        var device = await _devices.GetApprovedAsync(input.ToProof(), AbpSession.GetUserId());
        (device.PackageIssuedAt, device.LastContactAt) = (Clock.Now, Clock.Now);
        // Or its own silence until now would make it look as if it were giving away its places
        await CurrentUnitOfWork.SaveChangesAsync();

        return await _packages.CreateAsync(device);
    }

    /// <summary>
    /// Also from a device that was revoked: what it did is not lost, but someone has to decide about it.
    /// </summary>
    [UnitOfWork(IsDisabled = true)]
    public async Task<PushResultDto> PushOperationsAsync(PushOperationsDto input)
    {
        var userId = AbpSession.GetUserId();
        var device = await _transaction.ReadAsync(() => _devices.GetAsync(input.ToProof(), userId));
        var results = new List<OperationResultDto>();
        foreach (var operation in input.Operations)
        {
            var result = await _sync.TakeAsync(device, userId, operation);
            results.Add(result);
            if (result.Result == null)
            {
                break; // The next ones may build on it
            }
        }

        return new PushResultDto { Results = results };
    }
}

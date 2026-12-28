using Abp.Application.Services.Dto;
using Abp.Auditing;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.Runtime.Session;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Authorization.Login;
using Nabda.Branches;
using Nabda.Doctors;
using Nabda.Medical;
using Nabda.Offline.Dto;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Offline;

/// <summary>
/// The browsers that may work offline. Each one speaks for itself with the key it was registered with; the doctor
/// decides about all of them.
/// </summary>
[AbpAuthorize]
public class OfflineDeviceAppService : NabdaAppServiceBase, IOfflineDeviceAppService
{
    private static readonly string[] WorkPermissions =
    {
        PermissionNames.Clinic_Queue, PermissionNames.Clinic_Appointments_View
    };

    private readonly DeviceManager _manager;
    private readonly DeviceSecrets _secrets;
    private readonly DoctorAccess _doctorAccess;
    private readonly PasswordLoginManager _passwords;
    private readonly MedicalAuthors _names;
    private readonly IRepository<RegisteredDevice, long> _devices;
    private readonly IRepository<Branch> _branches;

    public OfflineDeviceAppService(
        DeviceManager manager,
        DeviceSecrets secrets,
        DoctorAccess doctorAccess,
        PasswordLoginManager passwords,
        MedicalAuthors names,
        IRepository<RegisteredDevice, long> devices,
        IRepository<Branch> branches)
    {
        _manager = manager;
        _secrets = secrets;
        _doctorAccess = doctorAccess;
        _passwords = passwords;
        _names = names;
        _devices = devices;
        _branches = branches;
    }

    [AbpAllowAnonymous]
    [DisableAuditing]
    public ChallengeDto GetChallenge()
    {
        return new ChallengeDto { Challenge = _secrets.CreateChallenge(), Now = Clock.Now };
    }

    /// <summary>Before anyone signs in: a device that was revoked has to delete its data.</summary>
    [AbpAllowAnonymous]
    public async Task<DeviceCheckDto> CheckDeviceAsync(CheckDeviceDto input)
    {
        return new DeviceCheckDto { MustWipe = await _manager.MustWipeAsync(input.ToProof(), input.IsWiped) };
    }

    /// <summary>Asks the doctor to approve this browser.</summary>
    public async Task<DeviceStateDto> RegisterAsync(RegisterDeviceDto input)
    {
        await _doctorAccess.CheckAsync(WorkPermissions);

        return ToState(await _manager.RegisterAsync(AbpSession.GetTenantId(), input.Name, input.PublicKey));
    }

    /// <summary>Every minute while there is internet. Also from a device that waits or was revoked, to learn that.</summary>
    [DisableAuditing]
    public async Task<DeviceStateDto> ContactAsync(DeviceContactDto input)
    {
        var device = await _manager.GetAsync(input.ToProof(), AbpSession.GetUserId());
        (device.LastContactAt, device.PendingCount) = (Clock.Now, input.PendingCount);

        return ToState(device);
    }

    /// <summary>
    /// To set a PIN, for the first time or after it was lost. The password is needed, so that a browser that was left
    /// signed in does not open what is locked.
    /// </summary>
    [DisableAuditing]
    [UnitOfWork(IsDisabled = true)] // A wrong password is counted, although this fails
    public async Task<RecoveryKeyDto> RecoverKeyAsync(RecoverKeyDto input)
    {
        var userId = AbpSession.GetUserId();
        if (!await _passwords.CheckPasswordAsync(userId, input.Password))
        {
            throw new UserFriendlyException(L("DevicePasswordWrong"));
        }

        using var unitOfWork = UnitOfWorkManager.Begin();
        await _manager.GetApprovedAsync(input.ToProof(), userId);
        await unitOfWork.CompleteAsync();

        return new RecoveryKeyDto { Key = _secrets.GetRecoveryKey(input.DeviceId, userId) };
    }

    /// <summary>The device is done for today and has deleted what it downloaded.</summary>
    public async Task ReleaseAsync(DeviceProofDto input)
    {
        DeviceManager.Release(await _manager.GetAsync(input.ToProof(), AbpSession.GetUserId()));
    }

    [AbpAuthorize(PermissionNames.Clinic_Devices)]
    public async Task<ListResultDto<DeviceDto>> GetAllAsync()
    {
        await _doctorAccess.CheckAsync(PermissionNames.Clinic_Devices);
        var devices = await _devices.GetAll().AsNoTracking()
            .OrderBy(d => d.Status).ThenBy(d => d.Name).ThenBy(d => d.Id).ToListAsync();
        var names = await _names.GetNamesAsync(devices.Select(d => d.CreatorUserId));
        var branches = await _branches.GetAll().ToDictionaryAsync(b => b.Id, b => b.Name);
        var mayBeOffline = RegisteredDevice.MayBeOffline(Clock.Now).Compile();

        return new ListResultDto<DeviceDto>(devices.ConvertAll(d => new DeviceDto
        {
            Id = d.Id,
            Name = d.Name,
            Status = d.Status,
            RegisteredBy = d.CreatorUserId == null ? null : names.GetValueOrDefault(d.CreatorUserId.Value),
            RegisteredAt = d.CreationTime,
            BranchId = d.BranchId,
            BranchName = d.BranchId == null ? null : branches.GetValueOrDefault(d.BranchId.Value),
            CanBook = d.CanBook,
            LastContactAt = d.LastContactAt,
            PendingCount = d.PendingCount,
            MayBeOffline = mayBeOffline(d),
            RevokedAt = d.RevokedAt,
            WipedAt = d.WipedAt
        }));
    }

    [AbpAuthorize(PermissionNames.Clinic_Devices)]
    public async Task ApproveAsync(ApproveDeviceDto input)
    {
        var doctorId = await _doctorAccess.CheckForWorkAsync(PermissionNames.Clinic_Devices);
        await _manager.ApproveAsync(doctorId, AbpSession.GetUserId(), input.Id, input.BranchId, input.CanBook);
    }

    /// <summary>The device was only turned off: nobody has to wait for it to close a session.</summary>
    [AbpAuthorize(PermissionNames.Clinic_Devices)]
    public async Task StopWaitingAsync(EntityDto<long> input)
    {
        await _doctorAccess.CheckAsync(PermissionNames.Clinic_Devices);
        DeviceManager.Release(await _devices.GetAsync(input.Id));
    }

    /// <summary>Also possible in a suspended clinic: a device can be lost at any time.</summary>
    [AbpAuthorize(PermissionNames.Clinic_Devices)]
    public async Task RevokeAsync(EntityDto<long> input)
    {
        await _doctorAccess.CheckAsync(PermissionNames.Clinic_Devices);
        await _manager.RevokeAsync(input.Id);
    }

    private DeviceStateDto ToState(RegisteredDevice device)
    {
        return new DeviceStateDto
        {
            DeviceId = device.PublicId,
            Name = device.Name,
            Status = device.Status,
            Code = device.Code,
            BranchId = device.BranchId,
            CanBook = device.CanBook,
            Challenge = _secrets.CreateChallenge(),
            Now = Clock.Now
        };
    }
}

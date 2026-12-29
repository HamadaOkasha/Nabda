using Abp.Authorization;
using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Branches;
using Nabda.Data;
using Nabda.Locking;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Offline;

/// <summary>The browsers of a clinic that may work offline. Only the doctor approves and revokes them.</summary>
public class DeviceManager : DomainService
{
    /// <summary>Waiting and approved ones.</summary>
    public const int MaxDevices = 20;

    private readonly DeviceSecrets _secrets;
    private readonly IAppLock _appLock;
    private readonly IRepository<RegisteredDevice, long> _devices;
    private readonly IRepository<Branch> _branches;

    public DeviceManager(
        DeviceSecrets secrets,
        IAppLock appLock,
        IRepository<RegisteredDevice, long> devices,
        IRepository<Branch> branches)
    {
        _secrets = secrets;
        _appLock = appLock;
        _devices = devices;
        _branches = branches;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <summary>Asks the doctor to approve this browser.</summary>
    [UnitOfWork(isTransactional: true)]
    public virtual async Task<RegisteredDevice> RegisterAsync(int tenantId, string name, string publicKey)
    {
        if (!DeviceSecrets.IsPublicKey(publicKey))
        {
            throw new UserFriendlyException(L("DeviceKeyInvalid"));
        }

        await LockAsync(tenantId);
        if (await _devices.CountAsync(d => d.Status != DeviceStatus.Revoked) >= MaxDevices)
        {
            throw new UserFriendlyException(L("DeviceTooMany", MaxDevices));
        }

        return await _devices.InsertAsync(new RegisteredDevice
        {
            TenantId = tenantId, PublicId = Guid.NewGuid(), Name = name.Trim(), PublicKey = publicKey
        });
    }

    /// <summary>Approves a device, or changes the branch and booking of one that is approved.</summary>
    /// <param name="branchId">Null for all branches.</param>
    [UnitOfWork(isTransactional: true)]
    public virtual async Task ApproveAsync(int doctorId, long userId, long id, int? branchId, bool canBook)
    {
        var device = await _devices.GetAsync(id);
        await LockAsync(device.TenantId);
        if (device.Status == DeviceStatus.Revoked)
        {
            throw new UserFriendlyException(L("DeviceIsRevoked"));
        }

        if (branchId != null && !await (await _branches.GetAllAsync())
                .AnyAsync(b => b.Id == branchId && b.OwnerDoctorId == doctorId))
        {
            throw new EntityNotFoundException(typeof(Branch), branchId);
        }

        if (canBook && branchId == null)
        {
            throw new UserFriendlyException(L("DeviceBookingNeedsBranch"));
        }

        var now = Clock.Now;
        var isMoving = device.CanBook && (!canBook || device.BranchId != branchId);
        if (isMoving && await MayHoldWorkAsync(device.Id, now))
        {
            throw new UserFriendlyException(L("DeviceBookingInUse", device.Name));
        }

        var other = canBook
            ? await _devices.FirstOrDefaultAsync(d => d.Id != id && d.CanBook && d.BranchId == branchId)
            : null;
        if (other != null)
        {
            if (await MayHoldWorkAsync(other.Id, now))
            {
                throw new UserFriendlyException(L("DeviceBookingInUse", other.Name));
            }

            other.CanBook = false;
            await CurrentUnitOfWork.SaveChangesAsync(); // Before the other one starts: there is only one per branch
        }

        if (device.Status == DeviceStatus.Pending)
        {
            var last = await (await _devices.GetAllAsync()).MaxAsync(d => d.Code) ?? 0;
            if (last >= RegisteredDevice.MaxCode)
            {
                throw new UserFriendlyException(L("DeviceCodesUsed"));
            }

            (device.Code, device.Status) = (last + 1, DeviceStatus.Approved);
            (device.ApprovedAt, device.ApprovedByUserId) = (now, userId);
        }

        (device.BranchId, device.CanBook) = (branchId, canBook);
    }

    /// <summary>
    /// The device is lost or no longer used. It deletes its data when it is next in contact, and what it still sends waits
    /// for a decision.
    /// </summary>
    public async Task RevokeAsync(long id)
    {
        var device = await _devices.GetAsync(id);
        if (device.Status != DeviceStatus.Revoked)
        {
            (device.Status, device.CanBook, device.RevokedAt) = (DeviceStatus.Revoked, false, Clock.Now);
        }
    }

    /// <summary>
    /// The device was only turned off, or has work of someone who does not come back: nobody waits for it. What it still
    /// sends is taken all the same.
    /// </summary>
    public static void StopWaiting(RegisteredDevice device)
    {
        (device.PackageIssuedAt, device.IgnoredCount) = (null, device.PendingCount);
    }

    /// <summary>The device is in contact, and says how much it still has to send.</summary>
    public static void SetContact(RegisteredDevice device, int pendingCount)
    {
        (device.LastContactAt, device.PendingCount) = (Clock.Now, pendingCount);
        device.IgnoredCount = Math.Min(device.IgnoredCount, pendingCount);
    }

    /// <summary>The device of the current clinic that this request comes from, whatever its status.</summary>
    /// <exception cref="AbpAuthorizationException">It is not known, or the proof is wrong or too old.</exception>
    public async Task<RegisteredDevice> GetAsync(DeviceProof proof, long userId)
    {
        var device = await _devices.FirstOrDefaultAsync(d => d.PublicId == proof.DeviceId);
        if (device == null || !_secrets.IsValid(proof, device.PublicKey, userId))
        {
            throw new AbpAuthorizationException(L("DeviceNotKnown"));
        }

        return device;
    }

    /// <summary>Like <see cref="GetAsync"/>, for what only an approved device gets.</summary>
    public async Task<RegisteredDevice> GetApprovedAsync(DeviceProof proof, long userId)
    {
        var device = await GetAsync(proof, userId);

        return device.Status == DeviceStatus.Approved
            ? device
            : throw new UserFriendlyException(L("DeviceNotApproved"));
    }

    /// <summary>
    /// For the browser itself, before anyone signs in: whether it has to delete its data. An unknown device and a wrong
    /// proof get the same answer as one that may stay.
    /// </summary>
    /// <param name="isWiped">It has done so.</param>
    [UnitOfWork]
    public virtual async Task<bool> MustWipeAsync(DeviceProof proof, bool isWiped)
    {
        RegisteredDevice found;
        using (CurrentUnitOfWork.DisableFilter(NabdaDataFilters.ClinicData, AbpDataFilters.MustHaveTenant))
        {
            found = await (await _devices.GetAllAsync()).AsNoTracking()
                .FirstOrDefaultAsync(d => d.PublicId == proof.DeviceId);
        }

        if (found?.Status != DeviceStatus.Revoked || !_secrets.IsValid(proof, found.PublicKey, 0))
        {
            return false;
        }

        if (isWiped && found.WipedAt == null)
        {
            using (CurrentUnitOfWork.SetTenantId(found.TenantId))
            {
                (await _devices.GetAsync(found.Id)).WipedAt = Clock.Now;
                await CurrentUnitOfWork.SaveChangesAsync();
            }
        }

        return true;
    }

    /// <summary>The devices whose work in this branch may not have arrived yet.</summary>
    public async Task<List<string>> GetUnsyncedAsync(int branchId, DateTime now)
    {
        var devices = (await _devices.GetAllAsync()).AsNoTracking()
            .Where(d => d.Status == DeviceStatus.Approved && (d.BranchId == branchId || d.BranchId == null));

        return await devices.Where(RegisteredDevice.MayBeOffline(now))
            .Union(devices.Where(d => d.PendingCount > d.IgnoredCount))
            .OrderBy(d => d.Name).Select(d => d.Name).ToListAsync();
    }

    /// <summary>
    /// The name of the device that may be giving away the clinic's own places of this branch now, without anyone seeing it.
    /// </summary>
    public async Task<string> FindHolderOfPlacesAsync(int branchId, DateTime now)
    {
        return await (await _devices.GetAllAsync()).AsNoTracking()
            .Where(RegisteredDevice.MayBeOffline(now))
            .Where(d => d.CanBook && d.BranchId == branchId)
            .Select(d => d.Name).FirstOrDefaultAsync();
    }

    private async Task<bool> MayHoldWorkAsync(long id, DateTime now)
    {
        var device = (await _devices.GetAllAsync()).Where(d => d.Id == id);

        return await device.AnyAsync(d => d.PendingCount > d.IgnoredCount) ||
               await device.Where(RegisteredDevice.MayBeOffline(now)).AnyAsync();
    }

    private async Task LockAsync(int tenantId)
    {
        try
        {
            await _appLock.AcquireAsync(AppLockNames.Devices(tenantId));
        }
        catch (TimeoutException)
        {
            throw new UserFriendlyException(L("PleaseTryAgain"));
        }
    }
}

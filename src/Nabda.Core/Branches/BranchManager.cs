using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Runtime.Session;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Bookings;
using Nabda.FollowUps;
using Nabda.Geography;
using Nabda.Scheduling;
using Nabda.Services;
using Nabda.Validation;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Branches;

/// <summary>What the doctor writes about a branch.</summary>
public record BranchDetails(
    string Name, string Address, int GeoUnitId, decimal? Latitude, decimal? Longitude, string Phone);

/// <summary>
/// The rules of the branches. Call the methods that change one only after
/// <see cref="Doctors.DoctorAccess.CheckForChangeAsync"/>: its lock keeps the limits.
/// </summary>
public class BranchManager : DomainService
{
    /// <summary>Paused branches included.</summary>
    public const int MaxTotal = 20;

    private readonly IRepository<Branch> _branches;
    private readonly IRepository<ServiceBranch> _serviceBranches;
    private readonly IRepository<ScheduleSession> _sessions;
    private readonly IRepository<FollowUpPolicy> _followUpPolicies;
    private readonly IRepository<FollowUpPolicyBranch> _followUpBranches;
    private readonly GeoUnitManager _geoUnitManager;
    private readonly IBranchLimit _branchLimit;
    private readonly IAffectedAppointments _affectedAppointments;

    public IAbpSession AbpSession { get; set; } = NullAbpSession.Instance;

    public BranchManager(
        IRepository<Branch> branches,
        IRepository<ServiceBranch> serviceBranches,
        IRepository<ScheduleSession> sessions,
        IRepository<FollowUpPolicy> followUpPolicies,
        IRepository<FollowUpPolicyBranch> followUpBranches,
        GeoUnitManager geoUnitManager,
        IBranchLimit branchLimit,
        IAffectedAppointments affectedAppointments)
    {
        _branches = branches;
        _serviceBranches = serviceBranches;
        _sessions = sessions;
        _followUpPolicies = followUpPolicies;
        _followUpBranches = followUpBranches;
        _geoUnitManager = geoUnitManager;
        _branchLimit = branchLimit;
        _affectedAppointments = affectedAppointments;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    public async Task<Branch> CreateAsync(int doctorId, BranchDetails details)
    {
        if (await _branches.CountAsync(b => b.OwnerDoctorId == doctorId) >= MaxTotal)
        {
            throw new UserFriendlyException(L("BranchTotalLimitReached", MaxTotal));
        }

        await CheckActiveLimitAsync(doctorId);

        var branch = new Branch { OwnerDoctorId = doctorId, TenantId = AbpSession.TenantId };
        await SetAsync(branch, details);
        await _branches.InsertAndGetIdAsync(branch);

        return branch;
    }

    public async Task SetAsync(Branch branch, BranchDetails details)
    {
        // A branch stays where it is even if its area has been deactivated since
        if (details.GeoUnitId != branch.GeoUnitId)
        {
            var geoUnit = await _geoUnitManager.LockForUseAsync(details.GeoUnitId);
            if (geoUnit == null || !Branch.CanBeIn(geoUnit)
                || !await _geoUnitManager.HasActiveAncestorsAsync(geoUnit))
            {
                throw new UserFriendlyException(L("BranchAreaInvalid"));
            }
        }

        if ((details.Latitude == null) != (details.Longitude == null))
        {
            throw new UserFriendlyException(L("BranchCoordinatesIncomplete"));
        }

        string phone = null;
        if (!string.IsNullOrWhiteSpace(details.Phone)
            && !PhoneNumbers.TryNormalize(details.Phone, out phone)
            && !PhoneNumbers.TryNormalizeLandline(details.Phone, out phone))
        {
            throw new UserFriendlyException(L("BranchPhoneInvalid"));
        }

        branch.Name = details.Name.Trim();
        branch.Address = details.Address.Trim();
        branch.GeoUnitId = details.GeoUnitId;
        branch.Latitude = details.Latitude;
        branch.Longitude = details.Longitude;
        branch.Phone = phone;
    }

    public async Task<ChangeResult> UnpublishAsync(Branch branch, int confirmedCount)
    {
        var result = await CheckAffectedAsync(branch, confirmedCount);
        if (result.Saved)
        {
            branch.IsPublished = false;
        }

        return result;
    }

    public async Task<ChangeResult> PauseAsync(Branch branch, int confirmedCount)
    {
        var result = await CheckAffectedAsync(branch, confirmedCount);
        if (result.Saved)
        {
            branch.IsActive = false;
            branch.InactiveReason = BranchInactiveReason.Doctor;
        }

        return result;
    }

    public async Task ResumeAsync(Branch branch)
    {
        if (branch.IsActive)
        {
            return;
        }

        await CheckActiveLimitAsync(branch.OwnerDoctorId);
        branch.IsActive = true;
        branch.InactiveReason = null;
    }

    public async Task DeleteAsync(Branch branch)
    {
        if ((await _affectedAppointments.GetFutureAsync(branch.Id, null)).Count > 0)
        {
            throw new UserFriendlyException(L("BranchHasAppointments"));
        }

        await _serviceBranches.DeleteAsync(l => l.BranchId == branch.Id);
        await RemoveFromFollowUpsAsync(branch.Id);
        // Their rows of services stay, as for a deleted service
        await _sessions.DeleteAsync(s => s.BranchId == branch.Id);
        await _branches.DeleteAsync(branch);
    }

    /// <summary>
    /// Without branches a policy means all of them. So if this was its only one, it stops for new visits until the doctor
    /// chooses, and patients who already have a follow-up can use any branch.
    /// </summary>
    private async Task RemoveFromFollowUpsAsync(int branchId)
    {
        foreach (var link in await _followUpBranches.GetAllListAsync(b => b.BranchId == branchId))
        {
            if (await _followUpBranches.CountAsync(b => b.ServiceId == link.ServiceId && b.BranchId != branchId) == 0)
            {
                (await _followUpPolicies.GetAsync(link.ServiceId)).IsEnabled = false;
            }

            await _followUpBranches.DeleteAsync(link);
        }
    }

    private async Task<ChangeResult> CheckAffectedAsync(Branch branch, int confirmedCount)
    {
        return ChangeResult.For(await _affectedAppointments.GetFutureAsync(branch.Id, null), confirmedCount);
    }

    private async Task CheckActiveLimitAsync(int doctorId)
    {
        var max = await _branchLimit.GetMaxActiveAsync(AbpSession.TenantId);
        if (await _branches.CountAsync(b => b.OwnerDoctorId == doctorId && b.IsActive) >= max)
        {
            throw new UserFriendlyException(L("BranchLimitReached", max));
        }
    }
}

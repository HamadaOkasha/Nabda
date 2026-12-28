using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Notifications;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Doctors;

/// <param name="FullName">Null in any of these means no change.</param>
public record ProfileChangeRequest(string FullName, int? SpecialtyId, DoctorTitle? Title, string LicenseNumber);

/// <summary>A published doctor's own requests to change what needs a review. The page keeps the old values until then.</summary>
public class DoctorProfileChangeManager : DomainService
{
    private readonly DoctorApplicationManager _applicationManager;
    private readonly IRepository<DoctorProfileChange, long> _changes;

    public DoctorProfileChangeManager(
        DoctorApplicationManager applicationManager, IRepository<DoctorProfileChange, long> changes)
    {
        _applicationManager = applicationManager;
        _changes = changes;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <summary>The last request, whatever became of it. Null if there was none.</summary>
    public Task<DoctorProfileChange> FindLastAsync(int doctorId)
    {
        return _changes.GetAll().AsNoTracking()
            .Where(c => c.DoctorId == doctorId)
            .OrderByDescending(c => c.Id)
            .FirstOrDefaultAsync();
    }

    /// <summary>Takes the place of a request that still waits.</summary>
    public Task RequestAsync(long userId, ProfileChangeRequest request)
    {
        var name = string.IsNullOrWhiteSpace(request.FullName) ? null : _applicationManager.CheckName(request.FullName).Name;
        var license = LicenseNumbers.Normalize(request.LicenseNumber);
        if (license?.Length > LicenseNumbers.MaxLength)
        {
            throw new UserFriendlyException(L("DocumentNumberTooLong", LicenseNumbers.MaxLength));
        }

        return _applicationManager.ChangeAsync(userId, async (doctor, application) =>
        {
            if (!application.IsPublished)
            {
                throw new UserFriendlyException(L("ProfileChangeNotNeeded"));
            }

            var change = await _changes.FirstOrDefaultAsync(c =>
                c.DoctorId == doctor.Id && c.Status == ProfileChangeStatus.Pending)
                ?? new DoctorProfileChange { DoctorId = doctor.Id };

            change.NewName = name == doctor.FullName ? null : name;
            change.NewSpecialtyId = request.SpecialtyId == doctor.SpecialtyId ? null : request.SpecialtyId;
            // The reviewer may have approved another title than the one asked for
            var title = doctor.FinalApprovedAt != null ? doctor.ApprovedTitle : doctor.RequestedTitle;
            change.NewTitle = request.Title == title ? null : request.Title;
            change.NewLicenseNumber = license == doctor.LicenseNumber ? null : license;

            if (change.NewName == null && change.NewSpecialtyId == null && change.NewTitle == null &&
                change.NewLicenseNumber == null)
            {
                throw new UserFriendlyException(L("ProfileChangeEmpty"));
            }

            if (change.NewSpecialtyId != null &&
                !await _applicationManager.IsActiveSpecialtyAsync(change.NewSpecialtyId.Value))
            {
                throw new UserFriendlyException(L("SpecialtyNotAvailable"));
            }

            if (change.NewLicenseNumber != null)
            {
                await _applicationManager.ClaimLicenseNumberAsync(doctor.Id, change.NewLicenseNumber);
            }

            await _changes.InsertOrUpdateAsync(change);
            await _applicationManager.TellPlatformAsync(doctor.Id, Notices.ProfileChangeToReview);
            return true;
        });
    }

    /// <summary>Takes back a request that still waits.</summary>
    public Task CancelAsync(long userId)
    {
        return _applicationManager.ChangeAsync(userId, async (doctor, _) =>
        {
            await _changes.DeleteAsync(c => c.DoctorId == doctor.Id && c.Status == ProfileChangeStatus.Pending);
            return true;
        });
    }
}

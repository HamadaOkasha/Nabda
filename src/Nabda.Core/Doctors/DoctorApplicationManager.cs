using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Locking;
using Nabda.Specialties;
using Nabda.Text;
using Nabda.Timing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Transactions;

namespace Nabda.Doctors;

/// <summary>
/// A doctor's own application. Everything is found from the signed-in account, never from an ID a client sends.
/// </summary>
public class DoctorApplicationManager : DomainService
{
    private readonly IRepository<Doctor> _doctors;
    private readonly IRepository<DoctorApplication> _applications;
    private readonly IRepository<DoctorDocument, long> _documents;
    private readonly IRepository<DoctorProfileChange, long> _changes;
    private readonly IRepository<Specialty> _specialties;
    private readonly DoctorStatusManager _statusManager;
    private readonly IAppLock _appLock;
    private readonly IPublishedBranchCheck _branches;

    public DoctorApplicationManager(
        IRepository<Doctor> doctors,
        IRepository<DoctorApplication> applications,
        IRepository<DoctorDocument, long> documents,
        IRepository<DoctorProfileChange, long> changes,
        IRepository<Specialty> specialties,
        DoctorStatusManager statusManager,
        IAppLock appLock,
        IPublishedBranchCheck branches)
    {
        _doctors = doctors;
        _applications = applications;
        _documents = documents;
        _changes = changes;
        _specialties = specialties;
        _statusManager = statusManager;
        _appLock = appLock;
        _branches = branches;

        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <summary>The name as it is stored, and as it is searched.</summary>
    public (string Name, string Normalized) CheckName(string fullName)
    {
        var name = (fullName ?? "").Trim();
        var normalized = ArabicText.Normalize(name);
        if (normalized.Length == 0)
        {
            throw new UserFriendlyException(L("NameRequired"));
        }

        // Normalizing expands some characters, so a name that fits can give a normalized one that does not.
        if (name.Length > Doctor.MaxNameLength || normalized.Length > Doctor.MaxNameLength)
        {
            throw new UserFriendlyException(L("NameTooLong", Doctor.MaxNameLength));
        }

        return (name, normalized);
    }

    /// <summary>The doctor of the account and their application.</summary>
    /// <exception cref="EntityNotFoundException">The account is not a doctor's.</exception>
    [UnitOfWork]
    public virtual async Task<(Doctor Doctor, DoctorApplication Application)> GetAsync(long userId)
    {
        using (UnitOfWorkManager.Current.SetTenantId(null))
        {
            var doctor = await _doctors.FirstOrDefaultAsync(d => d.UserId == userId)
                         ?? throw new EntityNotFoundException(typeof(Doctor), userId);

            return (doctor, await _applications.SingleAsync(a => a.DoctorId == doctor.Id));
        }
    }

    /// <summary>The documents of a doctor that have not been replaced, newest first.</summary>
    [UnitOfWork]
    public virtual async Task<List<DoctorDocument>> GetDocumentsAsync(int doctorId)
    {
        using (UnitOfWorkManager.Current.SetTenantId(null))
        {
            return await _documents.GetAll()
                .Where(d => d.DoctorId == doctorId && d.Status != DocumentStatus.Superseded)
                .OrderByDescending(d => d.Id)
                .ToListAsync();
        }
    }

    /// <summary>
    /// Every change a doctor makes goes through here: in its own transaction, one at a time for each doctor, and
    /// never while the application is under review.
    /// </summary>
    public async Task<T> ChangeAsync<T>(long userId, Func<Doctor, DoctorApplication, Task<T>> change)
    {
        using var unitOfWork = UnitOfWorkManager.Begin(new UnitOfWorkOptions
        {
            Scope = TransactionScopeOption.RequiresNew,
            IsTransactional = true,
            IsolationLevel = System.Transactions.IsolationLevel.ReadCommitted
        });

        T result;

        using (UnitOfWorkManager.Current.SetTenantId(null))
        {
            var doctorId = await _doctors.GetAll()
                .Where(d => d.UserId == userId).Select(d => (int?)d.Id).FirstOrDefaultAsync()
                ?? throw new EntityNotFoundException(typeof(Doctor), userId);

            // Read after the lock, so that the status is current.
            await _appLock.AcquireAsync("DoctorApplication:" + doctorId);
            var (doctor, application) = await GetAsync(userId);

            if (application.Status == ApplicationStatus.LicenseReview)
            {
                throw new UserFriendlyException(L("ApplicationUnderReview"));
            }

            result = await change(doctor, application);
            await unitOfWork.CompleteAsync();
        }

        return result;
    }

    /// <summary>
    /// After publishing, a new name, specialty or title needs a review, so they cannot be changed here.
    /// </summary>
    public Task UpdateProfileAsync(long userId, DoctorProfile profile)
    {
        var (name, normalized) = CheckName(profile.FullName);

        return ChangeAsync(userId, async (doctor, application) =>
        {
            var published = application.Status != ApplicationStatus.Draft &&
                            application.Status != ApplicationStatus.LicenseRejected;
            if (published && (name != doctor.FullName || profile.SpecialtyId != doctor.SpecialtyId ||
                              profile.RequestedTitle != doctor.RequestedTitle))
            {
                throw new UserFriendlyException(L("ProfileChangeNeedsReview"));
            }

            if (profile.SpecialtyId != doctor.SpecialtyId && !await IsActiveSpecialtyAsync(profile.SpecialtyId))
            {
                throw new UserFriendlyException(L("SpecialtyNotAvailable"));
            }

            doctor.FullName = name;
            doctor.NormalizedName = normalized;
            doctor.SpecialtyId = profile.SpecialtyId;
            doctor.RequestedTitle = profile.RequestedTitle;
            doctor.YearsOfExperience = profile.YearsOfExperience;
            doctor.Qualifications = Clean(profile.Qualifications);
            doctor.Bio = Clean(profile.Bio);
            doctor.ContactEmail = Clean(profile.ContactEmail);

            return true;
        });
    }

    /// <param name="version">The version the doctor was shown.</param>
    public Task AcceptAgreementAsync(long userId, string version)
    {
        if (version != DataProcessingAgreement.CurrentVersion)
        {
            throw new UserFriendlyException(L("AgreementHasChanged"));
        }

        return ChangeAsync(userId, (doctor, application) =>
        {
            // Accepting the same text again keeps the first time.
            if (application.AgreementVersion != version)
            {
                application.AgreementVersion = version;
                application.AgreementAcceptedAt = Clock.Now;
            }

            return Task.FromResult(true);
        });
    }

    [UnitOfWork]
    public virtual async Task<List<PublishRequirement>> GetMissingAsync(Doctor doctor, DoctorApplication application)
    {
        using (UnitOfWorkManager.Current.SetTenantId(null))
        {
            var documents = await GetUsableDocumentsAsync(doctor.Id);
            var missing = new List<PublishRequirement>();

            foreach (var requirement in Enum.GetValues<PublishRequirement>())
            {
                var met = requirement switch
                {
                    PublishRequirement.FullName => !string.IsNullOrWhiteSpace(doctor.FullName),
                    PublishRequirement.Specialty => await IsActiveSpecialtyAsync(doctor.SpecialtyId),
                    PublishRequirement.PracticeLicense => documents.Any(d => d.Type == DocumentType.PracticeLicense),
                    PublishRequirement.SyndicateCard => documents.Any(d => d.Type == DocumentType.SyndicateCard),
                    PublishRequirement.GraduationCertificate =>
                        documents.Any(d => d.Type == DocumentType.GraduationCertificate),
                    PublishRequirement.DataProcessingAgreement =>
                        application.AgreementVersion == DataProcessingAgreement.CurrentVersion,
                    PublishRequirement.PublishedBranch => await _branches.HasPublishedBranchAsync(doctor.Id),
                    _ => throw new NotSupportedException($"{requirement} has no check.")
                };

                if (!met)
                {
                    missing.Add(requirement);
                }
            }

            return missing;
        }
    }

    /// <summary>
    /// Sends the application to licence review, if nothing is missing. The licence number is claimed now: before
    /// this it is only on the document, so that a draft cannot hold the number of another doctor.
    /// </summary>
    /// <returns>What is missing. Empty if the application was sent.</returns>
    public async Task<List<PublishRequirement>> RequestPublishAsync(long userId)
    {
        try
        {
            return await ChangeAsync(userId, async (doctor, application) =>
            {
                var missing = await GetMissingAsync(doctor, application);
                if (missing.Count > 0)
                {
                    return missing;
                }

                var documents = await GetUsableDocumentsAsync(doctor.Id);
                var license = LicenseNumbers.Normalize(Newest(documents, DocumentType.PracticeLicense).Number);

                await _appLock.AcquireAsync("DoctorLicense:" + license);
                if (await _doctors.GetAll().AnyAsync(d => d.Id != doctor.Id && d.LicenseNumber == license) ||
                    await _changes.GetAll().AnyAsync(c => c.DoctorId != doctor.Id &&
                        c.Status == ProfileChangeStatus.Pending && c.NewLicenseNumber == license))
                {
                    throw new UserFriendlyException(L("LicenseNumberTaken"));
                }

                doctor.LicenseNumber = license;
                doctor.SyndicateNumber = Newest(documents, DocumentType.SyndicateCard).Number;
                await _statusManager.ChangeAsync(application, ApplicationStatus.LicenseReview);

                return missing;
            });
        }
        catch (DbUpdateException exception) when (LicenseNumbers.IsTaken(exception))
        {
            // The unique index is the backstop for a writer that did not take the lock.
            throw new UserFriendlyException(L("LicenseNumberTaken"));
        }
    }

    /// <summary>Waiting for review or accepted, not expired, and with the number a licence or card needs.</summary>
    private async Task<List<DoctorDocument>> GetUsableDocumentsAsync(int doctorId)
    {
        var today = EgyptTime.Today(Clock.Now);
        var documents = await _documents.GetAll()
            .Where(d => d.DoctorId == doctorId &&
                        (d.Status == DocumentStatus.Pending || d.Status == DocumentStatus.Accepted))
            .ToListAsync();

        return documents
            .Where(d => !DoctorDocument.NeedsNumberAndExpiry(d.Type) ||
                        (!string.IsNullOrEmpty(d.Number) && d.ExpiryDate >= today))
            .ToList();
    }

    private static DoctorDocument Newest(IEnumerable<DoctorDocument> documents, DocumentType type)
    {
        return documents.Where(d => d.Type == type).OrderByDescending(d => d.Id).First();
    }

    private Task<bool> IsActiveSpecialtyAsync(int specialtyId)
    {
        return _specialties.GetAll().AnyAsync(s => s.Id == specialtyId && s.IsActive);
    }

    private static string Clean(string text)
    {
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }
}

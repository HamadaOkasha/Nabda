using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Locking;
using Nabda.Notifications;
using Nabda.Outbox;
using Nabda.Specialties;
using Nabda.Text;
using Nabda.Timing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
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
    private readonly IOutbox _outbox;

    public DoctorApplicationManager(
        IRepository<Doctor> doctors,
        IRepository<DoctorApplication> applications,
        IRepository<DoctorDocument, long> documents,
        IRepository<DoctorProfileChange, long> changes,
        IRepository<Specialty> specialties,
        DoctorStatusManager statusManager,
        IAppLock appLock,
        IPublishedBranchCheck branches,
        IOutbox outbox)
    {
        _doctors = doctors;
        _applications = applications;
        _documents = documents;
        _changes = changes;
        _specialties = specialties;
        _statusManager = statusManager;
        _appLock = appLock;
        _branches = branches;
        _outbox = outbox;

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
    public Task<T> ChangeAsync<T>(long userId, Func<Doctor, DoctorApplication, Task<T>> change)
    {
        return RunLockedAsync(d => d.UserId == userId, (doctor, application) =>
            doctor.AccountStatus != AccountStatus.Active
                ? throw new UserFriendlyException(L("DoctorAccountNotActive"))
                : application.Status == ApplicationStatus.LicenseReview
                    ? throw new UserFriendlyException(L("ApplicationUnderReview"))
                    : change(doctor, application));
    }

    /// <summary>
    /// For a reviewer or a worker, who has already been allowed: in its own transaction, and never while the doctor or
    /// another reviewer changes the same application.
    /// </summary>
    internal Task<T> ChangeForReviewAsync<T>(int doctorId, Func<Doctor, DoctorApplication, Task<T>> change)
    {
        return RunLockedAsync(d => d.Id == doctorId, change);
    }

    /// <summary><see cref="ChangeForReviewAsync{T}"/> for a decision about the application itself.</summary>
    /// <param name="version">Of the application that the caller saw. It is refused if it has changed since.</param>
    internal async Task ReviewAsync(int applicationId, byte[] version, Func<Doctor, DoctorApplication, Task> review)
    {
        int? doctorId;
        using (var unitOfWork = UnitOfWorkManager.Begin(TransactionScopeOption.RequiresNew))
        {
            doctorId = await _applications.GetAll()
                .Where(a => a.Id == applicationId).Select(a => (int?)a.DoctorId).FirstOrDefaultAsync();
            await unitOfWork.CompleteAsync();
        }

        await ChangeForReviewAsync(
            doctorId ?? throw new EntityNotFoundException(typeof(DoctorApplication), applicationId),
            async (doctor, application) =>
            {
                CheckVersion(application.RowVersion, version);
                await review(doctor, application);
                return true;
            });
    }

    internal void CheckVersion(byte[] current, byte[] seen)
    {
        if (seen == null || !current.AsSpan().SequenceEqual(seen))
        {
            throw new UserFriendlyException(L("ReviewHasChanged"));
        }
    }

    /// <summary>Whether everything that needs a document has an accepted one that has not expired.</summary>
    internal async Task<bool> HasValidDocumentsAsync(int doctorId)
    {
        var accepted = (await GetUsableDocumentsAsync(doctorId))
            .Where(d => d.Status == DocumentStatus.Accepted).Select(d => d.Type).ToList();

        return Enum.GetValues<DocumentType>().Where(DoctorDocument.NeedsNumberAndExpiry).All(accepted.Contains);
    }

    private async Task<T> RunLockedAsync<T>(
        Expression<Func<Doctor, bool>> which, Func<Doctor, DoctorApplication, Task<T>> change)
    {
        try
        {
            return await RunInTransactionAsync(which, change);
        }
        catch (DbUpdateException exception) when (LicenseNumbers.IsTaken(exception))
        {
            // The unique index is the backstop for a writer that did not take the lock.
            throw new UserFriendlyException(L("LicenseNumberTaken"));
        }
        catch (TimeoutException)
        {
            throw new UserFriendlyException(L("PleaseTryAgain"));
        }
    }

    private async Task<T> RunInTransactionAsync<T>(
        Expression<Func<Doctor, bool>> which, Func<Doctor, DoctorApplication, Task<T>> change)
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
                .Where(which).Select(d => (int?)d.Id).FirstOrDefaultAsync()
                ?? throw new EntityNotFoundException("There is no such doctor.");

            // Read after the lock, so that the status is current.
            await _appLock.AcquireAsync("DoctorApplication:" + doctorId);
            var doctor = await _doctors.GetAsync(doctorId);
            var application = await _applications.SingleAsync(a => a.DoctorId == doctorId);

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
            if (application.IsPublished && (name != doctor.FullName || profile.SpecialtyId != doctor.SpecialtyId ||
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
    public Task<List<PublishRequirement>> RequestPublishAsync(long userId)
    {
        return ChangeAsync(userId, async (doctor, application) =>
        {
            var missing = await GetMissingAsync(doctor, application);
            if (missing.Count > 0)
            {
                return missing;
            }

            var documents = await GetUsableDocumentsAsync(doctor.Id);
            var license = LicenseNumbers.Normalize(Newest(documents, DocumentType.PracticeLicense).Number);
            await ClaimLicenseNumberAsync(doctor.Id, license);

            doctor.LicenseNumber = license;
            doctor.SyndicateNumber = Newest(documents, DocumentType.SyndicateCard).Number;
            await _statusManager.ChangeAsync(application, ApplicationStatus.LicenseReview);
            await TellPlatformAsync(doctor.Id, Notices.ApplicationToReview);

            return missing;
        });
    }

    /// <summary>Something of this doctor waits for platform staff. Part of the change that is being saved.</summary>
    internal Task TellPlatformAsync(int doctorId, string notice)
    {
        return _outbox.EnqueueAsync(StaffNotice.Type, new StaffNotice.Payload(notice, DoctorId: doctorId));
    }

    /// <summary>
    /// Refuses a number that another doctor has or asks for, and keeps others from taking it until the transaction ends.
    /// </summary>
    /// <param name="license">As normalized by <see cref="LicenseNumbers"/>.</param>
    internal async Task ClaimLicenseNumberAsync(int doctorId, string license)
    {
        await _appLock.AcquireAsync("DoctorLicense:" + license);
        if (await _doctors.GetAll().AnyAsync(d => d.Id != doctorId && d.LicenseNumber == license) ||
            await _changes.GetAll().AnyAsync(c => c.DoctorId != doctorId &&
                c.Status == ProfileChangeStatus.Pending && c.NewLicenseNumber == license))
        {
            throw new UserFriendlyException(L("LicenseNumberTaken"));
        }
    }

    /// <summary>Waiting for review or accepted, not expired, and with the number a licence or card needs.</summary>
    internal async Task<List<DoctorDocument>> GetUsableDocumentsAsync(int doctorId)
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

    internal Task<bool> IsActiveSpecialtyAsync(int specialtyId)
    {
        return _specialties.GetAll().AnyAsync(s => s.Id == specialtyId && s.IsActive);
    }

    private static string Clean(string text)
    {
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }
}

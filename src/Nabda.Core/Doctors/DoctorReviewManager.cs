using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Outbox;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Transactions;

namespace Nabda.Doctors;

/// <summary>
/// What a reviewer decides about a doctor: the application, a renewed document, or a change of a published page. The
/// caller has checked the permission. Each decision runs in its own transaction, and tells the doctor.
/// </summary>
public class DoctorReviewManager : DomainService
{
    private readonly DoctorApplicationManager _applicationManager;
    private readonly DoctorStatusManager _statusManager;
    private readonly IRepository<DoctorApplication> _applications;
    private readonly IRepository<DoctorDocument, long> _documents;
    private readonly IRepository<DoctorProfileChange, long> _changes;
    private readonly IOutbox _outbox;

    public DoctorReviewManager(
        DoctorApplicationManager applicationManager,
        DoctorStatusManager statusManager,
        IRepository<DoctorApplication> applications,
        IRepository<DoctorDocument, long> documents,
        IRepository<DoctorProfileChange, long> changes,
        IOutbox outbox)
    {
        _applicationManager = applicationManager;
        _statusManager = statusManager;
        _applications = applications;
        _documents = documents;
        _changes = changes;
        _outbox = outbox;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <summary>
    /// Accepts the licence and every document that waits. The doctor's page can be shown from now on; bookings start only
    /// after payment and the final approval.
    /// </summary>
    /// <param name="version">Of the application the reviewer saw. It may have come back with other documents since.</param>
    public Task AcceptAsync(int applicationId, byte[] version)
    {
        return ReviewApplicationAsync(applicationId, version, async (doctor, application) =>
        {
            // A document can expire and a branch can close while the application waits
            if ((await _applicationManager.GetMissingAsync(doctor, application)).Count > 0)
            {
                throw new UserFriendlyException(L("ReviewRequirementsMissing"));
            }

            foreach (var document in await GetPendingAsync(doctor.Id))
            {
                await AcceptAsync(document);
            }

            await _statusManager.ChangeAsync(application, ApplicationStatus.Published);
            await TellAsync(doctor, DoctorMessage.LicenseAccepted);
        });
    }

    /// <param name="documentIds">The documents to upload again. The others stay as they are.</param>
    public Task RejectAsync(int applicationId, byte[] version, string reason, IReadOnlyCollection<long> documentIds)
    {
        return ReviewApplicationAsync(applicationId, version, async (doctor, application) =>
        {
            var pending = await GetPendingAsync(doctor.Id);
            foreach (var id in documentIds.Distinct())
            {
                var document = pending.SingleOrDefault(d => d.Id == id)
                    ?? throw new EntityNotFoundException(typeof(DoctorDocument), id);
                _statusManager.Change(document, DocumentStatus.Rejected, reason);
            }

            await _statusManager.ChangeAsync(application, ApplicationStatus.LicenseRejected, reason);
            await TellAsync(doctor, DoctorMessage.LicenseRejected);
        });
    }

    /// <summary>Accepts a document that a published doctor has renewed or added. It replaces the one in force.</summary>
    public Task AcceptDocumentAsync(long documentId)
    {
        return ReviewDocumentAsync(documentId, async (doctor, document) =>
        {
            var isUsable = (await _applicationManager.GetUsableDocumentsAsync(doctor.Id)).Any(d => d.Id == document.Id);
            if (!isUsable)
            {
                throw new UserFriendlyException(L("DocumentAlreadyExpired"));
            }

            await AcceptAsync(document);

            if (document.Type == DocumentType.PracticeLicense)
            {
                var license = LicenseNumbers.Normalize(document.Number);
                if (license != doctor.LicenseNumber)
                {
                    await _applicationManager.ClaimLicenseNumberAsync(doctor.Id, license);
                    doctor.LicenseNumber = license;
                }
            }
            else if (document.Type == DocumentType.SyndicateCard)
            {
                doctor.SyndicateNumber = document.Number;
            }

            await UnitOfWorkManager.Current.SaveChangesAsync();
            var accepted = (await _applicationManager.GetUsableDocumentsAsync(doctor.Id))
                .Where(d => d.Status == DocumentStatus.Accepted)
                .Select(d => d.Type)
                .ToList();
            if (Enum.GetValues<DocumentType>().Where(DoctorDocument.NeedsNumberAndExpiry).All(accepted.Contains))
            {
                _statusManager.EndRequiredUpdate(doctor);
            }

            await TellAsync(doctor, DoctorMessage.DocumentAccepted, document.Type);
        });
    }

    /// <summary>The document in force stays in force.</summary>
    public Task RejectDocumentAsync(long documentId, string reason)
    {
        return ReviewDocumentAsync(documentId, async (doctor, document) =>
        {
            _statusManager.Change(document, DocumentStatus.Rejected, reason);
            await TellAsync(doctor, DoctorMessage.DocumentRejected, document.Type);
        });
    }

    /// <param name="version">Of the request the reviewer saw: the doctor may have changed it since.</param>
    public Task AcceptProfileChangeAsync(long changeId, byte[] version)
    {
        return ReviewChangeAsync(changeId, version, async (doctor, change) =>
        {
            if (change.NewName != null)
            {
                (doctor.FullName, doctor.NormalizedName) = _applicationManager.CheckName(change.NewName);
            }

            if (change.NewSpecialtyId != null)
            {
                if (!await _applicationManager.IsActiveSpecialtyAsync(change.NewSpecialtyId.Value))
                {
                    throw new UserFriendlyException(L("SpecialtyNotAvailable"));
                }

                doctor.SpecialtyId = change.NewSpecialtyId.Value;
            }

            if (change.NewTitle != null)
            {
                doctor.RequestedTitle = change.NewTitle;
                // Before the final approval no title is shown, so there is none to replace
                if (doctor.FinalApprovedAt != null)
                {
                    doctor.ApprovedTitle = change.NewTitle;
                }
            }

            if (change.NewLicenseNumber != null)
            {
                await _applicationManager.ClaimLicenseNumberAsync(doctor.Id, change.NewLicenseNumber);
                doctor.LicenseNumber = change.NewLicenseNumber;
            }

            _statusManager.Change(change, ProfileChangeStatus.Accepted);
            await TellAsync(doctor, DoctorMessage.ProfileChangeAccepted);
        });
    }

    public Task RejectProfileChangeAsync(long changeId, byte[] version, string reason)
    {
        return ReviewChangeAsync(changeId, version, async (doctor, change) =>
        {
            _statusManager.Change(change, ProfileChangeStatus.Rejected, reason);
            await TellAsync(doctor, DoctorMessage.ProfileChangeRejected);
        });
    }

    private async Task ReviewApplicationAsync(
        int applicationId, byte[] version, Func<Doctor, DoctorApplication, Task> review)
    {
        var doctorId = await FindDoctorAsync(() => _applications.GetAll().Where(a => a.Id == applicationId).Select(a => (int?)a.DoctorId))
            ?? throw new EntityNotFoundException(typeof(DoctorApplication), applicationId);

        await _applicationManager.ChangeForReviewAsync(doctorId, async (doctor, application) =>
        {
            CheckVersion(application.RowVersion, version);
            await review(doctor, application);
            return true;
        });
    }

    private async Task ReviewDocumentAsync(long documentId, Func<Doctor, DoctorDocument, Task> review)
    {
        var doctorId = await FindDoctorAsync(() => _documents.GetAll().Where(d => d.Id == documentId).Select(d => (int?)d.DoctorId))
            ?? throw new EntityNotFoundException(typeof(DoctorDocument), documentId);

        await _applicationManager.ChangeForReviewAsync(doctorId, async (doctor, application) =>
        {
            // Before publishing, documents are reviewed with the application
            if (!application.IsPublished)
            {
                throw new UserFriendlyException(L("DoctorDocumentStatusChangeNotAllowed"));
            }

            await review(doctor, await _documents.GetAsync(documentId));
            return true;
        });
    }

    private async Task ReviewChangeAsync(long changeId, byte[] version, Func<Doctor, DoctorProfileChange, Task> review)
    {
        var doctorId = await FindDoctorAsync(() => _changes.GetAll().Where(c => c.Id == changeId).Select(c => (int?)c.DoctorId))
            ?? throw new EntityNotFoundException(typeof(DoctorProfileChange), changeId);

        await _applicationManager.ChangeForReviewAsync(doctorId, async (doctor, _) =>
        {
            var change = await _changes.GetAsync(changeId);
            CheckVersion(change.RowVersion, version);
            await review(doctor, change);
            return true;
        });
    }

    private void CheckVersion(byte[] current, byte[] seen)
    {
        if (seen == null || !current.AsSpan().SequenceEqual(seen))
        {
            throw new UserFriendlyException(L("ReviewHasChanged"));
        }
    }

    /// <summary>Only the ID, which never changes: everything else is read after the lock.</summary>
    private async Task<int?> FindDoctorAsync(Func<IQueryable<int?>> query)
    {
        using var unitOfWork = UnitOfWorkManager.Begin(TransactionScopeOption.RequiresNew);
        var doctorId = await query().FirstOrDefaultAsync();
        await unitOfWork.CompleteAsync();

        return doctorId;
    }

    private Task<List<DoctorDocument>> GetPendingAsync(int doctorId)
    {
        return _documents.GetAll()
            .Where(d => d.DoctorId == doctorId && d.Status == DocumentStatus.Pending)
            .ToListAsync();
    }

    private async Task AcceptAsync(DoctorDocument document)
    {
        var inForce = await _documents.FirstOrDefaultAsync(d =>
            d.DoctorId == document.DoctorId && d.Type == document.Type && d.Status == DocumentStatus.Accepted);
        if (inForce != null)
        {
            _statusManager.Change(inForce, DocumentStatus.Superseded);
            // First, because the database allows one accepted document of a type
            await UnitOfWorkManager.Current.SaveChangesAsync();
        }

        _statusManager.Change(document, DocumentStatus.Accepted);
    }

    private Task TellAsync(Doctor doctor, DoctorMessage message, DocumentType? documentType = null)
    {
        return _outbox.EnqueueAsync(
            DoctorNotification.Type, new DoctorNotification.Payload(doctor.Id, message, documentType));
    }
}

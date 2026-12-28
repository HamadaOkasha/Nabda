using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Runtime.Session;
using Abp.Timing;
using Abp.UI;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nabda.Doctors;

/// <summary>
/// The only way to change the status of an application or a document. Who may ask for a change is checked by the
/// caller; this checks that the change is possible.
/// </summary>
public class DoctorStatusManager : DomainService
{
    private static readonly HashSet<(ApplicationStatus, ApplicationStatus)> ApplicationTransitions = new()
    {
        (ApplicationStatus.Draft, ApplicationStatus.LicenseReview),
        (ApplicationStatus.LicenseReview, ApplicationStatus.Published),
        (ApplicationStatus.LicenseReview, ApplicationStatus.LicenseRejected),
        (ApplicationStatus.LicenseRejected, ApplicationStatus.LicenseReview),
        (ApplicationStatus.Published, ApplicationStatus.PaymentUnderReview),
        (ApplicationStatus.PaymentUnderReview, ApplicationStatus.Published),
        (ApplicationStatus.PaymentUnderReview, ApplicationStatus.Provisioning),
        (ApplicationStatus.Published, ApplicationStatus.Provisioning),
        (ApplicationStatus.Provisioning, ApplicationStatus.Completed)
    };

    private static readonly HashSet<(DocumentStatus, DocumentStatus)> DocumentTransitions = new()
    {
        (DocumentStatus.Pending, DocumentStatus.Accepted),
        (DocumentStatus.Pending, DocumentStatus.Rejected),
        // Replaced by a newer upload before anyone reviewed it.
        (DocumentStatus.Pending, DocumentStatus.Superseded),
        // Replaced by an accepted renewal.
        (DocumentStatus.Accepted, DocumentStatus.Superseded)
    };

    private readonly IRepository<DoctorApplicationStatusHistory, long> _history;
    private readonly IRepository<Doctor> _doctors;
    private readonly IAbpSession _session;

    public DoctorStatusManager(
        IRepository<DoctorApplicationStatusHistory, long> history, IRepository<Doctor> doctors, IAbpSession session)
    {
        _history = history;
        _doctors = doctors;
        _session = session;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <summary>A reason is required to reject.</summary>
    public async Task ChangeAsync(DoctorApplication application, ApplicationStatus status, string reason = null)
    {
        if (!ApplicationTransitions.Contains((application.Status, status)))
        {
            throw new UserFriendlyException(L("DoctorApplicationStatusChangeNotAllowed"));
        }

        var rejected = status == ApplicationStatus.LicenseRejected;
        reason = CheckReason(reason, rejected);

        await _history.InsertAsync(new DoctorApplicationStatusHistory
        {
            ApplicationId = application.Id,
            FromStatus = application.Status,
            ToStatus = status,
            Reason = reason
        });

        // A rejected licence gives up its number, so that it cannot keep the real holder out.
        if (rejected)
        {
            var doctor = await _doctors.FirstOrDefaultAsync(d => d.Id == application.DoctorId);
            if (doctor != null)
            {
                doctor.LicenseNumber = null;
            }
        }

        application.Status = status;
        application.RejectReason = rejected ? reason : null;
    }

    /// <summary>
    /// A reason is required to reject. To accept a renewal, supersede the accepted document and save first:
    /// the database allows only one accepted document of a type.
    /// </summary>
    public void Change(DoctorDocument document, DocumentStatus status, string reason = null)
    {
        if (!DocumentTransitions.Contains((document.Status, status)))
        {
            throw new UserFriendlyException(L("DoctorDocumentStatusChangeNotAllowed"));
        }

        var rejected = status == DocumentStatus.Rejected;
        reason = CheckReason(reason, rejected);

        // Superseding is not a review: an accepted document keeps who accepted it.
        if (status != DocumentStatus.Superseded)
        {
            document.ReviewedBy = _session.GetUserId();
            document.ReviewedAt = Clock.Now;
        }

        document.Status = status;
        document.RejectReason = rejected ? reason : null;
    }

    /// <summary>A reason is required to reject.</summary>
    public void Change(DoctorProfileChange change, ProfileChangeStatus status, string reason = null)
    {
        if (change.Status != ProfileChangeStatus.Pending || status == ProfileChangeStatus.Pending)
        {
            throw new UserFriendlyException(L("DoctorProfileChangeStatusChangeNotAllowed"));
        }

        var rejected = status == ProfileChangeStatus.Rejected;
        reason = CheckReason(reason, rejected);

        change.ReviewedBy = _session.GetUserId();
        change.ReviewedAt = Clock.Now;
        change.Status = status;
        change.RejectReason = rejected ? reason : null;
    }

    /// <summary>A required document has expired: no new bookings until a renewal is accepted.</summary>
    public void RequireUpdate(Doctor doctor)
    {
        if (doctor.VerificationStatus != VerificationStatus.Rejected)
        {
            doctor.VerificationStatus = VerificationStatus.RequiresUpdate;
        }
    }

    /// <summary>All required documents are valid again.</summary>
    public void EndRequiredUpdate(Doctor doctor)
    {
        if (doctor.VerificationStatus == VerificationStatus.RequiresUpdate)
        {
            doctor.VerificationStatus =
                doctor.FinalApprovedAt != null ? VerificationStatus.Approved : VerificationStatus.Pending;
        }
    }

    /// <summary>The final approval, after payment.</summary>
    public void Approve(Doctor doctor, DoctorTitle? title)
    {
        doctor.VerificationStatus = VerificationStatus.Approved;
        doctor.ApprovedTitle = title;
        doctor.FinalApprovedAt = Clock.Now;
    }

    /// <summary>
    /// The final review found that this doctor cannot work with Nabda. It is for good: the account is disabled and cannot
    /// be activated again. The doctor reads the reason.
    /// </summary>
    public void RejectFinally(Doctor doctor, string reason)
    {
        if (doctor.FinalApprovedAt != null || doctor.VerificationStatus == VerificationStatus.Rejected)
        {
            throw new UserFriendlyException(L("DoctorApplicationStatusChangeNotAllowed"));
        }

        doctor.AccountStatusReason = CheckReason(reason, true);
        doctor.AccountStatus = AccountStatus.Disabled;
        doctor.VerificationStatus = VerificationStatus.Rejected;
        // Given up, as with a rejected licence, so that it cannot keep the real holder out
        doctor.LicenseNumber = null;
    }

    /// <summary>A reason is required to suspend.</summary>
    public void ChangeAccount(Doctor doctor, AccountStatus status, string reason = null)
    {
        if (doctor.AccountStatus == status || doctor.VerificationStatus == VerificationStatus.Rejected)
        {
            throw new UserFriendlyException(L("DoctorAccountStatusChangeNotAllowed"));
        }

        var stopped = status != AccountStatus.Active;
        doctor.AccountStatusReason = CheckReason(reason, stopped);
        doctor.AccountStatus = status;
    }

    /// <summary>Takes the page away from visitors, or brings it back. A reason is required to hide.</summary>
    public void ChangeVisibility(Doctor doctor, bool isHidden, string reason = null)
    {
        if (isHidden == (doctor.HiddenAt != null))
        {
            throw new UserFriendlyException(L("DoctorAccountStatusChangeNotAllowed"));
        }

        doctor.HiddenReason = CheckReason(reason, isHidden);
        doctor.HiddenAt = isHidden ? Clock.Now : null;
    }

    internal string CheckReason(string reason, bool required)
    {
        reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (required && reason == null)
        {
            throw new UserFriendlyException(L("RejectReasonRequired"));
        }

        if (reason?.Length > Doctor.MaxReasonLength)
        {
            throw new UserFriendlyException(L("ReasonTooLong", Doctor.MaxReasonLength));
        }

        return reason;
    }
}

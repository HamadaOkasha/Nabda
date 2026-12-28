using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Outbox;
using Nabda.Timing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Doctors;

/// <summary>
/// Reminds doctors of a licence or card that is about to expire, once for each <see cref="ExpiryThreshold"/>, and stops
/// new bookings when it has. Bookings that exist stay.
/// </summary>
public class DocumentExpiryManager : DomainService
{
    private static readonly DocumentType[] ExpiringTypes =
        Enum.GetValues<DocumentType>().Where(DoctorDocument.NeedsNumberAndExpiry).ToArray();

    private readonly DoctorApplicationManager _applicationManager;
    private readonly DoctorStatusManager _statusManager;
    private readonly IRepository<DoctorDocument, long> _documents;
    private readonly IRepository<DocumentExpiryReminder, long> _reminders;
    private readonly IOutbox _outbox;

    public DocumentExpiryManager(
        DoctorApplicationManager applicationManager,
        DoctorStatusManager statusManager,
        IRepository<DoctorDocument, long> documents,
        IRepository<DocumentExpiryReminder, long> reminders,
        IOutbox outbox)
    {
        _applicationManager = applicationManager;
        _statusManager = statusManager;
        _documents = documents;
        _reminders = reminders;
        _outbox = outbox;
    }

    /// <summary>The nearest one that has been reached: after days without a run, the earlier ones are not sent.</summary>
    public static ExpiryThreshold? GetThreshold(DateOnly expiryDate, DateOnly today)
    {
        var daysLeft = expiryDate.DayNumber - today.DayNumber;

        return daysLeft switch
        {
            < 0 => ExpiryThreshold.Expired,
            <= (int)ExpiryThreshold.SevenDays => ExpiryThreshold.SevenDays,
            <= (int)ExpiryThreshold.ThirtyDays => ExpiryThreshold.ThirtyDays,
            <= (int)ExpiryThreshold.SixtyDays => ExpiryThreshold.SixtyDays,
            _ => null
        };
    }

    /// <summary>Safe to run on several servers at once, and again after a failure. One bad row does not stop the rest.</summary>
    public async Task RunAsync()
    {
        var today = EgyptTime.Today(Clock.Now);
        foreach (var (documentId, doctorId) in await FindAsync(today))
        {
            try
            {
                await _applicationManager.ChangeForReviewAsync(doctorId, async (doctor, _) =>
                {
                    await HandleAsync(doctor, documentId, today);
                    return true;
                });
            }
            catch (Exception exception)
            {
                Logger.Error($"The expiry of document {documentId} could not be handled.", exception);
            }
        }
    }

    private async Task<List<(long DocumentId, int DoctorId)>> FindAsync(DateOnly today)
    {
        using var unitOfWork = UnitOfWorkManager.Begin(System.Transactions.TransactionScopeOption.RequiresNew);

        var last = today.AddDays((int)ExpiryThreshold.SixtyDays);
        var documents = await _documents.GetAll()
            .Where(d => d.Status == DocumentStatus.Accepted && ExpiringTypes.Contains(d.Type) && d.ExpiryDate <= last)
            .Select(d => new
            {
                d.Id,
                d.DoctorId,
                d.ExpiryDate,
                Sent = _reminders.GetAll().Where(r => r.DocumentId == d.Id).Select(r => r.Threshold).ToList()
            })
            .ToListAsync();
        await unitOfWork.CompleteAsync();

        return documents
            .Where(d => !d.Sent.Contains(GetThreshold(d.ExpiryDate.Value, today).Value))
            .Select(d => (d.Id, d.DoctorId))
            .ToList();
    }

    /// <summary>Under the doctor's lock, so another server or a reviewer may have been here first.</summary>
    private async Task HandleAsync(Doctor doctor, long documentId, DateOnly today)
    {
        if (doctor.VerificationStatus == VerificationStatus.Rejected)
        {
            return; // For good: there is nothing left to renew
        }

        var document = await _documents.GetAsync(documentId);
        var threshold = GetThreshold(document.ExpiryDate.Value, today);
        if (document.Status != DocumentStatus.Accepted || threshold == null ||
            await _reminders.GetAll().AnyAsync(r => r.DocumentId == documentId && r.Threshold == threshold))
        {
            return;
        }

        var hasExpired = threshold == ExpiryThreshold.Expired;
        var isRenewed = await _documents.GetAll().AnyAsync(d =>
            d.DoctorId == doctor.Id && d.Type == document.Type && d.Status == DocumentStatus.Pending);
        // A renewal that waits for us needs nothing from the doctor, until bookings stop. Nothing is recorded, so that the
        // reminder is sent if the renewal is rejected.
        if (isRenewed && !hasExpired)
        {
            return;
        }

        await _reminders.InsertAsync(new DocumentExpiryReminder { DocumentId = documentId, Threshold = threshold.Value });
        if (hasExpired)
        {
            _statusManager.RequireUpdate(doctor);
        }

        await _outbox.EnqueueAsync(DoctorNotification.Type, new DoctorNotification.Payload(
            doctor.Id,
            hasExpired ? DoctorMessage.DocumentExpired : DoctorMessage.DocumentExpiring,
            document.Type,
            document.ExpiryDate));
    }
}

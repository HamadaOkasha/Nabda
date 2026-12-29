using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Bookings;
using Nabda.FollowUps;
using Nabda.Queue;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading.Tasks;

namespace Nabda.Medical;

public record MedicalVisitText(
    string Complaint,
    string Diagnosis,
    string Notes,
    string Treatment,
    IReadOnlyList<Medicine> Medicines,
    string Recommendations,
    DateOnly? RecommendedFollowUpDate);

public class MedicalVisitManager : DomainService
{
    private const int MaxFollowUpDays = 730;

    // Arabic as it is, which takes a third of the space
    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly MedicalLock _lock;
    private readonly IRepository<MedicalVisit, long> _visits;
    private readonly IRepository<MedicalVisitVersion, long> _versions;
    private readonly IRepository<Appointment, long> _appointments;
    private readonly IRepository<QueueEntry, long> _entries;
    private readonly FollowUpManager _followUps;

    public MedicalVisitManager(
        MedicalLock @lock,
        IRepository<MedicalVisit, long> visits,
        IRepository<MedicalVisitVersion, long> versions,
        IRepository<Appointment, long> appointments,
        IRepository<QueueEntry, long> entries,
        FollowUpManager followUps)
    {
        _lock = @lock;
        _visits = visits;
        _versions = versions;
        _appointments = appointments;
        _entries = entries;
        _followUps = followUps;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    public static IReadOnlyList<Medicine> ReadMedicines(string json)
    {
        return json == null ? Array.Empty<Medicine>() : JsonSerializer.Deserialize<List<Medicine>>(json, Json);
    }

    /// <summary>The patient is with the doctor, or has been.</summary>
    public async Task<bool> CanWriteAsync(Appointment appointment)
    {
        return appointment.Status == AppointmentStatus.Completed || await _entries.CountAsync(e =>
            e.AppointmentId == appointment.Id && e.Status == QueueStatus.InConsultation) > 0;
    }

    /// <summary>Adds a version. The earlier ones stay.</summary>
    /// <param name="seenVersion">Which one the doctor had on the screen, or 0.</param>
    /// <param name="isForHistory">Another text replaces it at once, so it is kept as it was written, with its mistakes.</param>
    /// <returns>The visit, with the number of the version that counts now.</returns>
    [UnitOfWork(isTransactional: true)]
    public virtual async Task<MedicalVisit> SaveAsync(
        long appointmentId, int seenVersion, MedicalVisitText text, bool isForHistory = false)
    {
        var appointment = await _appointments.GetAsync(appointmentId);
        await _lock.TakeAsync(appointment.TenantPatientId);
        if (!await CanWriteAsync(appointment))
        {
            throw new UserFriendlyException(L("MedicalVisitNotStarted"));
        }

        var visit = await _visits.FirstOrDefaultAsync(v => v.AppointmentId == appointmentId);
        CheckSeen(visit, seenVersion);
        var version = new MedicalVisitVersion
        {
            Complaint = MedicalLock.Clean(text.Complaint),
            Diagnosis = MedicalLock.Clean(text.Diagnosis),
            Notes = MedicalLock.Clean(text.Notes),
            Treatment = MedicalLock.Clean(text.Treatment),
            MedicinesJson = WriteMedicines(text.Medicines, !isForHistory),
            Recommendations = MedicalLock.Clean(text.Recommendations),
            RecommendedFollowUpDate = text.RecommendedFollowUpDate
        };
        if (version.Complaint == null && version.Diagnosis == null && version.Notes == null && version.Treatment == null
            && version.MedicinesJson == null && version.Recommendations == null && version.RecommendedFollowUpDate == null)
        {
            throw new UserFriendlyException(L("MedicalVisitEmpty"));
        }

        if (version.RecommendedFollowUpDate != null && !isForHistory)
        {
            var last = await GetLastFollowUpDateAsync(appointment, visit?.RecommendedFollowUpDate);
            if (version.RecommendedFollowUpDate <= appointment.LocalDate || version.RecommendedFollowUpDate > last)
            {
                throw new UserFriendlyException(L("FollowUpDateWrong", $"{last:yyyy-MM-dd}"));
            }
        }

        if (visit == null)
        {
            visit = new MedicalVisit
            {
                TenantId = appointment.TenantId, AppointmentId = appointmentId, TenantPatientId = appointment.TenantPatientId
            };
            await _visits.InsertAndGetIdAsync(visit);
        }

        var advised = visit.RecommendedFollowUpDate;
        await AddAsync(visit, version);
        if (isForHistory)
        {
            visit.RecommendedFollowUpDate = advised; // One that was not checked must not count
        }

        return visit;
    }

    /// <summary>
    /// Makes an earlier text count again, as it was, crossed out or not. For a doctor who chose it over what was written
    /// after it. Under the lock that <see cref="SaveAsync"/> has taken in the same transaction.
    /// </summary>
    public async Task RestoreAsync(long appointmentId, int seenVersion, MedicalVisitVersion earlier)
    {
        var visit = await _visits.FirstOrDefaultAsync(v => v.AppointmentId == appointmentId);
        CheckSeen(visit, seenVersion);
        await AddAsync(visit, Copy(earlier, earlier.IsVoided, earlier.VoidReason));
    }

    /// <param name="saved">The date that was advised before. It stays allowed, also if the period is shorter now.</param>
    public async Task<DateOnly> GetLastFollowUpDateAsync(Appointment appointment, DateOnly? saved)
    {
        var last = await _followUps.FindLastDayAsync(appointment) ?? appointment.LocalDate.AddDays(MaxFollowUpDays);

        return saved > last ? saved.Value : last;
    }

    /// <summary>It was written for the wrong patient, for example. What was written stays, crossed out.</summary>
    [UnitOfWork(isTransactional: true)]
    public virtual async Task<MedicalVisit> VoidAsync(long id, int seenVersion, string reason)
    {
        var visit = await _visits.GetAsync(id);
        await _lock.TakeAsync(visit.TenantPatientId);
        // Another request may have changed it before the lock
        var number = await (await _visits.GetAllAsync()).AsNoTracking()
            .Where(v => v.Id == id).Select(v => v.VersionNumber).SingleAsync();
        if (number != seenVersion || visit.VersionNumber != number)
        {
            throw new ChangedMeanwhileException(L("MedicalChangedMeanwhile"));
        }

        if (visit.IsVoided)
        {
            return visit;
        }

        var last = await (await _versions.GetAllAsync()).AsNoTracking()
            .SingleAsync(v => v.MedicalVisitId == id && v.VersionNumber == visit.VersionNumber);
        await AddAsync(visit, Copy(last, true, reason.Trim()));

        return visit;
    }

    private static MedicalVisitVersion Copy(MedicalVisitVersion version, bool isVoided, string voidReason)
    {
        return new MedicalVisitVersion
        {
            Complaint = version.Complaint,
            Diagnosis = version.Diagnosis,
            Notes = version.Notes,
            Treatment = version.Treatment,
            MedicinesJson = version.MedicinesJson,
            Recommendations = version.Recommendations,
            RecommendedFollowUpDate = version.RecommendedFollowUpDate,
            IsVoided = isVoided,
            VoidReason = voidReason
        };
    }

    private void CheckSeen(MedicalVisit visit, int seenVersion)
    {
        if ((visit?.VersionNumber ?? 0) != seenVersion)
        {
            throw new ChangedMeanwhileException(L("MedicalChangedMeanwhile"));
        }
    }

    private async Task AddAsync(MedicalVisit visit, MedicalVisitVersion version)
    {
        visit.VersionNumber++;
        visit.IsVoided = version.IsVoided;
        visit.RecommendedFollowUpDate = version.IsVoided ? null : version.RecommendedFollowUpDate;
        version.TenantId = visit.TenantId;
        version.MedicalVisitId = visit.Id;
        version.VersionNumber = visit.VersionNumber;
        await _versions.InsertAsync(version);
    }

    private string WriteMedicines(IReadOnlyList<Medicine> medicines, bool needsNames)
    {
        var clean = (medicines ?? Array.Empty<Medicine>())
            .Select(m => new Medicine(MedicalLock.Clean(m.Name), MedicalLock.Clean(m.Instructions)))
            .Where(m => m.Name != null || m.Instructions != null)
            .ToList();
        if (needsNames && clean.Any(m => m.Name == null))
        {
            throw new UserFriendlyException(L("MedicineNameRequired"));
        }

        return clean.Count == 0 ? null : JsonSerializer.Serialize(clean, Json);
    }
}

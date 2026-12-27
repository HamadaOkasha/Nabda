using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Microsoft.EntityFrameworkCore;
using Nabda.Doctors;
using Nabda.Scheduling;
using Nabda.Timing;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Bookings;

/// <summary>Why a doctor cannot be booked. For the clinic and platform staff only; do not show it to patients.</summary>
public enum NotBookableReason : byte
{
    AccountNotActive = 1,
    NotApproved = 2,
    AgreementNotAccepted = 3,
    DocumentsNotValid = 4,
    NoSubscription = 5,

    /// <summary>These two stop online bookings only.</summary>
    PageHidden = 6,
    BookingPaused = 7
}

/// <summary>Whether a doctor can be booked at all. Which times are free is for <see cref="SlotCalculator"/>.</summary>
public class BookingEligibility : DomainService
{
    private static readonly DocumentType[] RequiredDocuments = { DocumentType.PracticeLicense, DocumentType.SyndicateCard };

    private readonly IRepository<Doctor> _doctors;
    private readonly IRepository<DoctorApplication> _applications;
    private readonly IRepository<DoctorDocument, long> _documents;
    private readonly IRepository<DoctorSettings> _settings;
    private readonly ISubscriptionStatus _subscriptions;

    public BookingEligibility(
        IRepository<Doctor> doctors,
        IRepository<DoctorApplication> applications,
        IRepository<DoctorDocument, long> documents,
        IRepository<DoctorSettings> settings,
        ISubscriptionStatus subscriptions)
    {
        _doctors = doctors;
        _applications = applications;
        _documents = documents;
        _settings = settings;
        _subscriptions = subscriptions;
    }

    /// <summary>Call it as the doctor's clinic. A doctor who has not paid yet has none, and cannot be booked.</summary>
    /// <returns>Null if the doctor can be booked.</returns>
    public async Task<NotBookableReason?> GetReasonAsync(int doctorId, SlotChannel channel, DateTime now)
    {
        var doctor = await (await _doctors.GetAllAsync()).AsNoTracking().SingleAsync(d => d.Id == doctorId);
        if (doctor.AccountStatus != AccountStatus.Active)
        {
            return NotBookableReason.AccountNotActive;
        }

        if (doctor.VerificationStatus != VerificationStatus.Approved)
        {
            return NotBookableReason.NotApproved;
        }

        if (!await (await _applications.GetAllAsync()).AnyAsync(a => a.DoctorId == doctorId && a.AgreementVersion != null))
        {
            return NotBookableReason.AgreementNotAccepted;
        }

        var today = EgyptTime.Today(now);
        var validDocuments = await (await _documents.GetAllAsync())
            .Where(d => d.DoctorId == doctorId && d.Status == DocumentStatus.Accepted && d.ExpiryDate >= today)
            .Select(d => d.Type)
            .ToListAsync();
        if (RequiredDocuments.Except(validDocuments).Any())
        {
            return NotBookableReason.DocumentsNotValid;
        }

        if (doctor.TenantId == null || !await _subscriptions.AllowsBookingAsync(doctor.TenantId.Value))
        {
            return NotBookableReason.NoSubscription;
        }

        if (channel != SlotChannel.Online)
        {
            return null;
        }

        if (doctor.HiddenAt != null)
        {
            return NotBookableReason.PageHidden;
        }

        return await (await _settings.GetAllAsync()).AnyAsync(s => s.BookingPaused)
            ? NotBookableReason.BookingPaused
            : null;
    }
}

using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Microsoft.EntityFrameworkCore;
using Nabda.Bookings;
using Nabda.Branches;
using Nabda.Data;
using Nabda.Doctors;
using Nabda.MultiTenancy;
using Nabda.Scheduling;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.PublicPages;

/// <summary>What a visitor is told about booking online.</summary>
public enum PublicBookingState : byte
{
    Open = 1,

    /// <summary>The doctor has never paid, or their subscription has ended.</summary>
    NotSubscribed = 2,

    /// <summary>The doctor has paid, and the final review is not finished.</summary>
    UnderReview = 3,

    /// <summary>Any other reason. It is the clinic's business, so the visitor is not told which.</summary>
    Unavailable = 4
}

/// <summary>
/// Which doctors have a public page. Everything that shows a doctor to a visitor asks here, so that a page, its photo
/// and the sitemap cannot disagree.
/// </summary>
public class PublicDoctorFinder : DomainService
{
    private readonly IRepository<Doctor> _doctors;
    private readonly IRepository<DoctorApplication> _applications;
    private readonly IRepository<DoctorSlug> _slugs;
    private readonly IRepository<Branch> _branches;
    private readonly IRepository<Tenant> _tenants;
    private readonly BookingEligibility _eligibility;

    public PublicDoctorFinder(
        IRepository<Doctor> doctors,
        IRepository<DoctorApplication> applications,
        IRepository<DoctorSlug> slugs,
        IRepository<Branch> branches,
        IRepository<Tenant> tenants,
        BookingEligibility eligibility)
    {
        _doctors = doctors;
        _applications = applications;
        _slugs = slugs;
        _branches = branches;
        _tenants = tenants;
        _eligibility = eligibility;
    }

    /// <param name="slug">The current link, or an old one: compare it with the result to redirect.</param>
    /// <returns>Null if there is no such page, for whatever reason.</returns>
    [UnitOfWork]
    public virtual async Task<Doctor> FindAsync(string slug)
    {
        if (string.IsNullOrEmpty(slug) || slug.Length > Doctor.MaxSlugLength)
        {
            return null;
        }

        slug = slug.ToLowerInvariant();
        var doctorId = await _slugs.GetAll().Where(s => s.Slug == slug).Select(s => (int?)s.DoctorId).FirstOrDefaultAsync();

        return doctorId == null ? null : (await ReadVisibleAsync(q => q.Where(d => d.Id == doctorId))).SingleOrDefault();
    }

    [UnitOfWork]
    public virtual async Task<bool> HasPageAsync(int doctorId)
    {
        return (await ReadVisibleAsync(q => q.Where(d => d.Id == doctorId).Select(d => d.Id))).Count == 1;
    }

    /// <summary>Whether this is the current photo of a doctor who has a page.</summary>
    [UnitOfWork]
    public virtual async Task<bool> IsPublicPhotoAsync(Guid fileId)
    {
        return (await ReadVisibleAsync(q => q.Where(d => d.ProfileImageId == fileId).Select(d => d.Id))).Count > 0;
    }

    /// <summary>The current links of the doctors who have a page, oldest first.</summary>
    [UnitOfWork]
    public virtual async Task<List<string>> GetSlugsAsync(int maxCount)
    {
        return await ReadVisibleAsync(q => q.OrderBy(d => d.Id).Take(maxCount).Select(d => d.Slug));
    }

    /// <summary>Whether a visitor can book now. Which times are free is another question.</summary>
    [UnitOfWork]
    public virtual async Task<PublicBookingState> GetBookingStateAsync(Doctor doctor, DateTime now)
    {
        using (UnitOfWorkManager.Current.SetTenantId(doctor.TenantId))
        {
            var reason = await _eligibility.GetReasonAsync(doctor.Id, SlotChannel.Online, now);

            return reason switch
            {
                null => PublicBookingState.Open,
                NotBookableReason.NoSubscription => PublicBookingState.NotSubscribed,
                _ when doctor.TenantId == null => PublicBookingState.NotSubscribed,
                NotBookableReason.NotApproved when doctor.VerificationStatus == VerificationStatus.Pending =>
                    PublicBookingState.UnderReview,
                _ => PublicBookingState.Unavailable
            };
        }
    }

    // The branches of every clinic are looked at, and only what is read of the doctors leaves this method
    private async Task<List<T>> ReadVisibleAsync<T>(Func<IQueryable<Doctor>, IQueryable<T>> read)
    {
        using (UnitOfWorkManager.Current.DisableFilter(NabdaDataFilters.OwnerDoctor, AbpDataFilters.MayHaveTenant))
        {
            var applications = _applications.GetAll().Where(a =>
                a.Status != ApplicationStatus.Draft &&
                a.Status != ApplicationStatus.LicenseReview &&
                a.Status != ApplicationStatus.LicenseRejected); // DoctorApplication.IsPublished
            var closedClinics = _tenants.GetAll().Where(t => !t.IsActive);
            var branches = _branches.GetAll().Where(b => b.IsPublished && b.IsActive);

            return await read(_doctors.GetAll().AsNoTracking()
                    .Where(d => d.AccountStatus == AccountStatus.Active)
                    .Where(d => d.VerificationStatus != VerificationStatus.Rejected)
                    .Where(d => d.HiddenAt == null)
                    .Where(d => !closedClinics.Any(t => t.Id == d.TenantId))
                    .Where(d => applications.Any(a => a.DoctorId == d.Id))
                    .Where(d => branches.Any(b => b.OwnerDoctorId == d.Id)))
                .ToListAsync();
        }
    }
}

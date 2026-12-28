using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Microsoft.EntityFrameworkCore;
using Nabda.Bookings;
using Nabda.Branches;
using Nabda.Data;
using Nabda.Doctors;
using Nabda.Geography;
using Nabda.MultiTenancy;
using Nabda.Scheduling;
using Nabda.Specialties;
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

/// <summary>A branch that visitors can see, by numbers only.</summary>
public record PublicBranchPlace(int DoctorId, int SpecialtyId, int GeoUnitId);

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
    private readonly IRepository<Specialty> _specialties;
    private readonly IRepository<GeoUnit> _geoUnits;
    private readonly BookingEligibility _eligibility;

    public PublicDoctorFinder(
        IRepository<Doctor> doctors,
        IRepository<DoctorApplication> applications,
        IRepository<DoctorSlug> slugs,
        IRepository<Branch> branches,
        IRepository<Tenant> tenants,
        IRepository<Specialty> specialties,
        IRepository<GeoUnit> geoUnits,
        BookingEligibility eligibility)
    {
        _doctors = doctors;
        _applications = applications;
        _slugs = slugs;
        _branches = branches;
        _tenants = tenants;
        _specialties = specialties;
        _geoUnits = geoUnits;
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

    /// <summary>The doctors who match all that is given, those with the final approval first.</summary>
    /// <param name="words">From <see cref="DoctorSearchWords"/>.</param>
    /// <param name="placeId">A geographic unit of any level: branches in the units under it count too.</param>
    [UnitOfWork]
    public virtual async Task<(int TotalCount, List<Doctor> Doctors)> SearchAsync(
        IReadOnlyCollection<string> words, int? specialtyId, int? placeId, int skipCount, int maxCount)
    {
        return await WithVisibleAsync(async (doctors, branches) =>
        {
            if (specialtyId != null)
            {
                doctors = doctors.Where(d => d.SpecialtyId == specialtyId);
            }

            if (placeId != null)
            {
                // An area is at most three levels under a governorate
                var places = _geoUnits.GetAll().Where(u =>
                    u.Id == placeId ||
                    u.ParentId == placeId ||
                    u.Parent.ParentId == placeId ||
                    u.Parent.Parent.ParentId == placeId);
                doctors = doctors.Where(d => branches.Any(b => b.OwnerDoctorId == d.Id && places.Any(u => u.Id == b.GeoUnitId)));
            }

            foreach (var word in words)
            {
                var specialties = _specialties.GetAll()
                    .Where(s => s.NormalizedName.Contains(word) || s.NameEn.ToLower().Contains(word));
                var named = _geoUnits.GetAll()
                    .Where(u => u.NormalizedName.Contains(word) || u.NameEn.ToLower().Contains(word));
                var places = _geoUnits.GetAll().Where(u => named.Any(n =>
                    n.Id == u.Id ||
                    n.Id == u.ParentId ||
                    n.Id == u.Parent.ParentId ||
                    n.Id == u.Parent.Parent.ParentId));
                doctors = doctors.Where(d =>
                    d.NormalizedName.Contains(word) ||
                    specialties.Any(s => s.Id == d.SpecialtyId) ||
                    branches.Any(b => b.OwnerDoctorId == d.Id && places.Any(u => u.Id == b.GeoUnitId)));
            }

            return (
                await doctors.CountAsync(),
                await doctors
                    .OrderBy(d => d.FinalApprovedAt == null).ThenBy(d => d.NormalizedName).ThenBy(d => d.Id)
                    .Skip(skipCount).Take(maxCount)
                    .ToListAsync());
        });
    }

    /// <summary>Where the doctors who have a page are.</summary>
    [UnitOfWork]
    public virtual async Task<List<PublicBranchPlace>> GetPlacesAsync()
    {
        return await WithVisibleAsync((doctors, branches) => doctors
            .Join(branches, d => d.Id, b => b.OwnerDoctorId, (d, b) => new { d.Id, d.SpecialtyId, b.GeoUnitId })
            .Distinct()
            .Select(p => new PublicBranchPlace(p.Id, p.SpecialtyId, p.GeoUnitId))
            .ToListAsync());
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

    private Task<List<T>> ReadVisibleAsync<T>(Func<IQueryable<Doctor>, IQueryable<T>> read)
    {
        return WithVisibleAsync((doctors, _) => read(doctors).ToListAsync());
    }

    // The branches of every clinic are looked at. Of a branch, nothing but its place may leave this class
    private async Task<T> WithVisibleAsync<T>(Func<IQueryable<Doctor>, IQueryable<Branch>, Task<T>> read)
    {
        using (UnitOfWorkManager.Current.DisableFilter(NabdaDataFilters.OwnerDoctor, AbpDataFilters.MayHaveTenant))
        {
            var applications = _applications.GetAll().Where(a =>
                a.Status != ApplicationStatus.Draft &&
                a.Status != ApplicationStatus.LicenseReview &&
                a.Status != ApplicationStatus.LicenseRejected); // DoctorApplication.IsPublished
            var closedClinics = _tenants.GetAll().Where(t => !t.IsActive);
            var branches = _branches.GetAll().Where(b => b.IsPublished && b.IsActive);

            return await read(
                _doctors.GetAll().AsNoTracking()
                    .Where(d => d.AccountStatus == AccountStatus.Active)
                    .Where(d => d.VerificationStatus != VerificationStatus.Rejected)
                    .Where(d => d.HiddenAt == null)
                    .Where(d => !closedClinics.Any(t => t.Id == d.TenantId))
                    .Where(d => applications.Any(a => a.DoctorId == d.Id))
                    .Where(d => branches.Any(b => b.OwnerDoctorId == d.Id)),
                branches);
        }
    }
}

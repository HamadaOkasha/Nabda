using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Doctors;
using Nabda.Locking;
using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Nabda.PublicPages;

/// <summary>The only writer of page links.</summary>
public class DoctorSlugManager : DomainService
{
    public const int MinLength = 3;

    /// <summary>A link on printed cards and in search results should not change often.</summary>
    public const int MaxSlugsPerDoctor = 10;

    private static readonly Regex Format = new("^[a-z0-9]+(-[a-z0-9]+)*$", RegexOptions.CultureInvariant);

    private readonly IRepository<Doctor> _doctors;
    private readonly IRepository<DoctorSlug> _slugs;
    private readonly IAppLock _appLock;

    public DoctorSlugManager(IRepository<Doctor> doctors, IRepository<DoctorSlug> slugs, IAppLock appLock)
    {
        _doctors = doctors;
        _slugs = slugs;
        _appLock = appLock;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <summary>For a new doctor, in the transaction that creates them.</summary>
    internal Task AddFirstAsync(Doctor doctor)
    {
        return _slugs.InsertAsync(new DoctorSlug { DoctorId = doctor.Id, Slug = doctor.Slug });
    }

    /// <summary>
    /// Changes the link. The old one keeps working. Call it with the lock of the doctor, in a transaction.
    /// </summary>
    /// <returns>The link as it is stored.</returns>
    public async Task<string> ChangeAsync(int doctorId, string slug)
    {
        slug = (slug ?? "").Trim().ToLowerInvariant();
        if (slug.Length < MinLength || slug.Length > Doctor.MaxSlugLength || !Format.IsMatch(slug))
        {
            throw new UserFriendlyException(L("SlugInvalid", MinLength, Doctor.MaxSlugLength));
        }

        var doctor = await _doctors.GetAsync(doctorId);
        if (doctor.Slug == slug)
        {
            return slug;
        }

        try
        {
            // Two doctors asking for the same link at once; the unique index stays the backstop
            await _appLock.AcquireAsync("DoctorSlug:" + slug);
        }
        catch (TimeoutException)
        {
            throw new UserFriendlyException(L("PleaseTryAgain"));
        }

        var owner = await _slugs.GetAll().Where(s => s.Slug == slug).Select(s => (int?)s.DoctorId).FirstOrDefaultAsync();
        if (owner == null)
        {
            if (await _slugs.CountAsync(s => s.DoctorId == doctorId) >= MaxSlugsPerDoctor)
            {
                throw new UserFriendlyException(L("TooManySlugs", MaxSlugsPerDoctor));
            }

            await _slugs.InsertAsync(new DoctorSlug { DoctorId = doctorId, Slug = slug });
        }
        else if (owner != doctorId)
        {
            throw new UserFriendlyException(L("SlugTaken"));
        }

        doctor.Slug = slug;
        await CurrentUnitOfWork.SaveChangesAsync();

        return slug;
    }
}

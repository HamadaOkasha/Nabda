using Abp.Dependency;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Text;
using System.Threading.Tasks;

namespace Nabda.Specialties;

public class SpecialtyManager : DomainService
{
    private readonly IRepository<Specialty> _specialties;
    private readonly IIocManager _iocManager;

    public SpecialtyManager(IRepository<Specialty> specialties, IIocManager iocManager)
    {
        _specialties = specialties;
        _iocManager = iocManager;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    public async Task<Specialty> CreateAsync(string nameAr, string nameEn, int sortOrder)
    {
        var specialty = new Specialty { SortOrder = sortOrder };
        await SetNamesAsync(specialty, nameAr, nameEn);
        await _specialties.InsertAndGetIdAsync(specialty);
        return specialty;
    }

    public async Task SetNamesAsync(Specialty specialty, string nameAr, string nameEn)
    {
        nameAr = nameAr.Trim();
        nameEn = nameEn.Trim();
        var normalized = ArabicText.Normalize(nameAr);
        if (normalized.Length == 0)
        {
            throw new UserFriendlyException(L("NameRequired"));
        }

        var lowerEn = nameEn.ToLower();
        if (await _specialties.GetAll().AnyAsync(s =>
                s.Id != specialty.Id && (s.NormalizedName == normalized || s.NameEn.ToLower() == lowerEn)))
        {
            throw new UserFriendlyException(L("SpecialtyNameAlreadyExists"));
        }

        specialty.NameAr = nameAr;
        specialty.NameEn = nameEn;
        specialty.NormalizedName = normalized;
    }

    public async Task DeleteAsync(Specialty specialty)
    {
        foreach (var usage in _iocManager.IocContainer.ResolveAll<ISpecialtyUsage>())
        {
            if (await usage.IsInUseAsync(specialty.Id))
            {
                throw new UserFriendlyException(L("SpecialtyInUse"));
            }
        }

        await _specialties.DeleteAsync(specialty);
    }
}

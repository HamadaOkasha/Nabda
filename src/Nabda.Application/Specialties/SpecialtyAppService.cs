using Abp.Application.Services.Dto;
using Abp.Auditing;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Extensions;
using Abp.Linq.Extensions;
using Abp.Runtime.Caching;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Specialties.Dto;
using Nabda.Text;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Specialties;

[AbpAuthorize(PermissionNames.Platform_Specialties)]
public class SpecialtyAppService : NabdaAppServiceBase, ISpecialtyAppService
{
    private readonly IRepository<Specialty> _specialties;
    private readonly SpecialtyManager _specialtyManager;
    private readonly ICacheManager _cacheManager;

    public SpecialtyAppService(
        IRepository<Specialty> specialties,
        SpecialtyManager specialtyManager,
        ICacheManager cacheManager)
    {
        _specialties = specialties;
        _specialtyManager = specialtyManager;
        _cacheManager = cacheManager;
    }

    public async Task<PagedResultDto<SpecialtyDto>> GetAllAsync(PagedSpecialtyRequestDto input)
    {
        var keyword = input.Keyword?.Trim().ToLower();
        var normalized = ArabicText.Normalize(input.Keyword);

        var query = _specialties.GetAll()
            .WhereIf(!keyword.IsNullOrEmpty(), s =>
                (normalized != "" && s.NormalizedName.Contains(normalized)) || s.NameEn.ToLower().Contains(keyword))
            .WhereIf(input.IsActive.HasValue, s => s.IsActive == input.IsActive);

        var totalCount = await query.CountAsync();
        var items = await query
            .OrderBy(s => s.SortOrder).ThenBy(s => s.NameAr).ThenBy(s => s.Id)
            .PageBy(input)
            .ToListAsync();

        return new PagedResultDto<SpecialtyDto>(totalCount, items.Select(ToDto).ToList());
    }

    public async Task<SpecialtyDto> CreateAsync(CreateSpecialtyDto input)
    {
        return ToDto(await _specialtyManager.CreateAsync(input.NameAr, input.NameEn, input.SortOrder));
    }

    public async Task<SpecialtyDto> UpdateAsync(UpdateSpecialtyDto input)
    {
        var specialty = await _specialties.GetAsync(input.Id);
        await _specialtyManager.SetNamesAsync(specialty, input.NameAr, input.NameEn);
        specialty.SortOrder = input.SortOrder;
        return ToDto(specialty);
    }

    public async Task ActivateAsync(EntityDto input)
    {
        (await _specialties.GetAsync(input.Id)).IsActive = true;
    }

    public async Task DeactivateAsync(EntityDto input)
    {
        (await _specialties.GetAsync(input.Id)).IsActive = false;
    }

    public async Task DeleteAsync(EntityDto input)
    {
        await _specialtyManager.DeleteAsync(await _specialties.GetAsync(input.Id));
    }

    [AbpAllowAnonymous]
    [DisableAuditing]
    public async Task<ListResultDto<PublicSpecialtyDto>> GetActiveListAsync()
    {
        var items = await _cacheManager
            .GetCache<string, List<PublicSpecialtyDto>>(SpecialtyCacheInvalidator.CacheName)
            .GetAsync("Active", _ => _specialties.GetAll()
                .Where(s => s.IsActive)
                .OrderBy(s => s.SortOrder).ThenBy(s => s.NameAr).ThenBy(s => s.Id)
                .Select(s => new PublicSpecialtyDto { Id = s.Id, NameAr = s.NameAr, NameEn = s.NameEn })
                .ToListAsync());

        return new ListResultDto<PublicSpecialtyDto>(items);
    }

    private static SpecialtyDto ToDto(Specialty specialty)
    {
        return new SpecialtyDto
        {
            Id = specialty.Id,
            NameAr = specialty.NameAr,
            NameEn = specialty.NameEn,
            IsActive = specialty.IsActive,
            SortOrder = specialty.SortOrder
        };
    }
}

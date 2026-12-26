using Abp.Application.Services;
using Nabda.MultiTenancy.Dto;

namespace Nabda.MultiTenancy;

public interface ITenantAppService : IAsyncCrudAppService<TenantDto, int, PagedTenantResultRequestDto, CreateTenantDto, TenantDto>
{
}


using Abp.Application.Services;
using Nabda.PublicPages.Dto;
using System.Threading.Tasks;

namespace Nabda.PublicPages;

public interface IDoctorPageAppService : IApplicationService
{
    Task<DoctorPageDto> GetAsync();

    Task<DoctorPageDto> ChangeSlugAsync(ChangeSlugInput input);
}

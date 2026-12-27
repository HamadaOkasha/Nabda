using Abp.Application.Services;
using Nabda.Scheduling.Dto;
using System.Threading.Tasks;

namespace Nabda.Scheduling;

public interface IClinicSettingsAppService : IApplicationService
{
    Task<ClinicSettingsDto> GetAsync();

    Task<ClinicSettingsDto> UpdateAsync(ClinicSettingsDto input);
}

using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Medical.Dto;
using System.Threading.Tasks;

namespace Nabda.Medical;

public interface IMedicalRecordAppService : IApplicationService
{
    /// <param name="input">The ID of the patient.</param>
    Task<MedicalRecordDto> GetAsync(EntityDto<long> input);

    Task<SavedVersionDto> SaveAsync(SaveMedicalRecordInput input);

    /// <param name="input">The ID of the patient.</param>
    /// <returns>The last first.</returns>
    Task<ListResultDto<MedicalRecordVersionDto>> GetVersionsAsync(EntityDto<long> input);
}

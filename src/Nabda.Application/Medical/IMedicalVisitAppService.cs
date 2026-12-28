using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Medical.Dto;
using System.Threading.Tasks;

namespace Nabda.Medical;

public interface IMedicalVisitAppService : IApplicationService
{
    /// <summary>Everything written about a patient's visits, the last first.</summary>
    Task<PagedResultDto<MedicalVisitDto>> GetAllAsync(GetMedicalVisitsInput input);

    /// <param name="input">The ID of the appointment.</param>
    Task<AppointmentVisitDto> GetForAppointmentAsync(EntityDto<long> input);

    Task<SavedVersionDto> SaveAsync(SaveMedicalVisitInput input);

    Task VoidAsync(VoidMedicalVisitInput input);

    /// <returns>The last first.</returns>
    Task<ListResultDto<MedicalVisitVersionDto>> GetVersionsAsync(EntityDto<long> input);
}

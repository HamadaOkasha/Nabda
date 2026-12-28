using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Absences.Dto;
using Nabda.Dto;
using System.Threading.Tasks;

namespace Nabda.Absences;

public interface IEmergencyAbsenceAppService : IApplicationService
{
    /// <summary>Latest first.</summary>
    Task<PagedResultDto<EmergencyAbsenceDto>> GetAllAsync(PagedRequestDto input);

    /// <summary>With every appointment that it touched, and what became of each.</summary>
    Task<EmergencyAbsenceDetailsDto> GetAsync(EntityDto input);

    /// <summary>
    /// Records it and tells the patients. If it touches appointments, the first call only counts them, and the second one
    /// confirms the count.
    /// </summary>
    Task<EmergencyAbsenceResultDto> CreateAsync(CreateEmergencyAbsenceDto input);

    /// <summary>The doctor is back earlier, or does not have to leave.</summary>
    Task<EndedAbsenceDto> EndAsync(EndEmergencyAbsenceDto input);
}

using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Patients.Dto;
using System.Threading.Tasks;

namespace Nabda.Patients;

public interface IPatientAppService : IApplicationService
{
    Task<PagedResultDto<PatientDto>> GetAllAsync(GetPatientsDto input);
}

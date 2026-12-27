using Abp.Application.Services;
using Nabda.Doctors.Dto;
using System.Threading.Tasks;

namespace Nabda.Doctors;

public interface IDoctorApplicationAppService : IApplicationService
{
    Task<DoctorApplicationDto> GetAsync();

    Task UpdateProfileAsync(UpdateDoctorProfileInput input);

    Task<AgreementDto> GetAgreementAsync();

    Task AcceptAgreementAsync(AcceptAgreementInput input);

    Task RemovePhotoAsync();

    Task RequestProfileChangeAsync(RequestProfileChangeInput input);

    Task CancelProfileChangeAsync();

    Task<RequestPublishOutput> RequestPublishAsync();
}

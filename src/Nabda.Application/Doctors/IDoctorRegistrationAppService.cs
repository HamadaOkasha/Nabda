using Abp.Application.Services;
using Nabda.Doctors.Dto;
using System.Threading.Tasks;

namespace Nabda.Doctors;

public interface IDoctorRegistrationAppService : IApplicationService
{
    Task<SendOtpOutput> SendOtpAsync(SendOtpInput input);

    Task<VerifyOtpOutput> VerifyOtpAsync(VerifyOtpInput input);

    Task<RegisterDoctorOutput> RegisterAsync(RegisterDoctorInput input);
}

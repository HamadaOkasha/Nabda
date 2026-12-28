using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Bookings.Dto;
using System.Threading.Tasks;

namespace Nabda.Bookings;

public interface IAppointmentAppService : IApplicationService
{
    Task<PagedResultDto<AppointmentDto>> GetAllAsync(GetAppointmentsDto input);

    Task<AppointmentDetailsDto> GetAsync(EntityDto<long> input);

    PatientConsentDto GetConsent();

    Task<AppointmentDto> CreateAsync(CreateAppointmentDto input);

    Task ConfirmAsync(EntityDto<long> input);

    Task CancelAsync(CancelAppointmentDto input);

    Task RescheduleAsync(RescheduleAppointmentDto input);
}

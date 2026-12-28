using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Bookings.Dto;
using System.Threading.Tasks;

namespace Nabda.Bookings;

public interface IAppointmentAppService : IApplicationService
{
    Task<PagedResultDto<AppointmentDto>> GetAllAsync(GetAppointmentsDto input);

    /// <summary>The coming ones that a leave or closure has taken the time of. The clinic moves or cancels them.</summary>
    Task<ListResultDto<AppointmentDto>> GetWithoutDoctorAsync();

    /// <summary>Keeps that someone told the patient, so that nobody calls twice.</summary>
    Task SetContactedAsync(SetContactedDto input);

    Task<AppointmentDetailsDto> GetAsync(EntityDto<long> input);

    PatientConsentDto GetConsent();

    Task<AppointmentDto> CreateAsync(CreateAppointmentDto input);

    Task ConfirmAsync(EntityDto<long> input);

    Task CancelAsync(CancelAppointmentDto input);

    Task RescheduleAsync(RescheduleAppointmentDto input);
}

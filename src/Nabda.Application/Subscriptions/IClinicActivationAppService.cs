using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Subscriptions.Dto;
using System.Threading.Tasks;

namespace Nabda.Subscriptions;

public interface IClinicActivationAppService : IApplicationService
{
    /// <summary>Doctors whose licence was accepted, with their clinics.</summary>
    Task<PagedResultDto<ClinicDto>> GetAllAsync(GetClinicsInput input);

    Task ActivateAsync(ActivateClinicInput input);

    Task ApproveAsync(ApproveDoctorInput input);

    Task RejectAsync(RejectDoctorInput input);

    Task RefundAsync(RefundDoctorInput input);

    Task RenewAsync(RenewSubscriptionInput input);

    Task SuspendAsync(SuspendDoctorInput input);

    Task ReactivateAsync(ReactivateDoctorInput input);

    Task HideAsync(SuspendDoctorInput input);

    Task ShowAsync(ReactivateDoctorInput input);
}

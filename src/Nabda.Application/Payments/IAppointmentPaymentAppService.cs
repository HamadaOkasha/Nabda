using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Payments.Dto;
using System.Threading.Tasks;

namespace Nabda.Payments;

public interface IAppointmentPaymentAppService : IApplicationService
{
    Task<PagedResultDto<PaymentDto>> GetAllAsync(GetPaymentsDto input);

    Task<AppointmentMoneyDto> GetOfAppointmentAsync(EntityDto<long> input);

    Task AcceptAsync(AcceptPaymentDto input);

    Task RejectAsync(RejectPaymentDto input);

    Task RecordAsync(RecordPaymentDto input);

    Task AddChargeAsync(AddChargeDto input);

    Task VoidChargeAsync(VoidChargeDto input);

    Task RefundAsync(RefundPaymentDto input);
}

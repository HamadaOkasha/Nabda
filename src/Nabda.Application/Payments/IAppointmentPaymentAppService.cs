using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Payments.Dto;
using System.Threading.Tasks;

namespace Nabda.Payments;

public interface IAppointmentPaymentAppService : IApplicationService
{
    Task<PagedResultDto<PaymentDto>> GetAllAsync(GetPaymentsDto input);

    Task<AppointmentMoneyDto> GetOfAppointmentAsync(EntityDto<long> input);

    /// <summary>All of the clinic's accounts, also those that patients do not see now.</summary>
    Task<ListResultDto<PaymentAccountOptionDto>> GetAccountsAsync();

    Task AcceptAsync(AcceptPaymentDto input);

    Task RejectAsync(RejectPaymentDto input);

    Task RecordAsync(RecordPaymentDto input);

    Task AddChargeAsync(AddChargeDto input);

    Task VoidChargeAsync(VoidChargeDto input);

    Task RefundAsync(RefundPaymentDto input);
}

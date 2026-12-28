using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Payments.Dto;
using System.Threading.Tasks;

namespace Nabda.Payments;

public interface IPaymentAccountAppService : IApplicationService
{
    Task<ListResultDto<PaymentAccountDto>> GetAllAsync();

    Task<PaymentAccountDto> CreateAsync(PaymentAccountInputDto input);

    Task<PaymentAccountDto> UpdateAsync(PaymentAccountDto input);

    Task DeleteAsync(EntityDto input);
}

using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Payments.Dto;
using System.Threading.Tasks;

namespace Nabda.Payments;

public interface IPaymentAccountAppService : IApplicationService
{
    Task<ListResultDto<PaymentAccountUsageDto>> GetAllAsync();

    Task<PaymentAccountDto> CreateAsync(PaymentAccountInputDto input);

    Task<PaymentAccountDto> UpdateAsync(PaymentAccountDto input);

    /// <summary>Pauses an account, or shows it to patients again.</summary>
    Task SetActiveAsync(SetPaymentAccountActiveDto input);

    Task DeleteAsync(EntityDto input);
}

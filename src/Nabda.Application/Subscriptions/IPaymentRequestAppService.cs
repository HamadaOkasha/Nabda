using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Subscriptions.Dto;
using System.Threading.Tasks;

namespace Nabda.Subscriptions;

public interface IPaymentRequestAppService : IApplicationService
{
    /// <summary>Those that wait longest are first; the reviewed ones are newest first.</summary>
    Task<PagedResultDto<PaymentRequestDto>> GetAllAsync(GetPaymentRequestsInput input);

    /// <summary>The money is there: creates the clinic, or extends its time.</summary>
    Task ConfirmAsync(ConfirmPaymentRequestInput input);

    Task RejectAsync(RejectPaymentRequestInput input);
}

using Abp.Application.Services;
using Nabda.Subscriptions.Dto;
using System.Threading.Tasks;

namespace Nabda.Subscriptions;

public interface IDoctorPaymentAppService : IApplicationService
{
    Task<PaymentOptionsDto> GetAsync();
}

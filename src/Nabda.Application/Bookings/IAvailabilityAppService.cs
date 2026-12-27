using Abp.Application.Services;
using Nabda.Bookings.Dto;
using System.Threading.Tasks;

namespace Nabda.Bookings;

public interface IAvailabilityAppService : IApplicationService
{
    Task<AvailabilityDto> GetAsync(GetAvailabilityDto input);
}

using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.FollowUps.Dto;
using System.Threading.Tasks;

namespace Nabda.FollowUps;

public interface IFollowUpAppService : IApplicationService
{
    /// <param name="input">The service.</param>
    Task<FollowUpPolicyDto> GetPolicyAsync(EntityDto input);

    /// <summary>For visits that are completed from now on.</summary>
    Task UpdatePolicyAsync(FollowUpPolicyDto input);

    /// <param name="input">The first visit.</param>
    Task<FollowUpsDto> GetForAppointmentAsync(EntityDto<long> input);

    Task<BookedFollowUpDto> BookAsync(BookFollowUpDto input);
}

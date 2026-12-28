using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Queue.Dto;
using System.Threading.Tasks;

namespace Nabda.Queue;

/// <summary>
/// The IDs are those of queue entries, except where a method says otherwise. A step that has been done already changes
/// nothing.
/// </summary>
public interface IQueueAppService : IApplicationService
{
    Task<DailyQueueDto> GetAsync(GetDailyQueueDto input);

    /// <param name="input">The ID of the appointment.</param>
    /// <returns>The ID of the queue entry.</returns>
    Task<EntityDto<long>> CheckInAsync(EntityDto<long> input);

    Task<CallResultDto> CallNextAsync(QueueSessionInput input);

    Task StartAsync(EntityDto<long> input);

    /// <summary>Completes the appointment too.</summary>
    Task FinishAsync(EntityDto<long> input);

    /// <summary>They did not answer the call.</summary>
    Task SkipAsync(EntityDto<long> input);

    Task LeaveAsync(EntityDto<long> input);

    /// <summary>They were called or started by mistake.</summary>
    Task ReturnToWaitingAsync(EntityDto<long> input);

    Task MarkUrgentAsync(MarkUrgentDto input);

    Task UnmarkUrgentAsync(EntityDto<long> input);

    /// <summary>Who did not come has missed their appointment.</summary>
    Task<CloseSessionResultDto> CloseSessionAsync(QueueSessionInput input);
}

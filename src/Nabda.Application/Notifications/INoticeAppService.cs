using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Dto;
using Nabda.Notifications.Dto;
using System;
using System.Threading.Tasks;

namespace Nabda.Notifications;

public interface INoticeAppService : IApplicationService
{
    /// <summary>The latest first.</summary>
    Task<PagedResultDto<NoticeDto>> GetAllAsync(PagedRequestDto input);

    /// <returns>No more than <see cref="UserNotices.MaxCounted"/>.</returns>
    Task<int> GetUnreadCountAsync();

    /// <summary>Does nothing if it is not a notice of the caller.</summary>
    Task MarkReadAsync(EntityDto<Guid> input);

    Task MarkAllReadAsync();
}

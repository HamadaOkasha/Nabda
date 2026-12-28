using Abp;
using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.Runtime.Session;
using Nabda.Authorization.Users;
using Nabda.Dto;
using Nabda.Notifications.Dto;
using System;
using System.Threading.Tasks;

namespace Nabda.Notifications;

/// <summary>
/// The notices of the caller, whoever they are. Those about something that the caller may no longer see are left out.
/// </summary>
[AbpAuthorize]
public class NoticeAppService : NabdaAppServiceBase, INoticeAppService
{
    private readonly UserNotices _notices;
    private readonly NoticeReader _reader;

    public NoticeAppService(UserNotices notices, NoticeReader reader)
    {
        _notices = notices;
        _reader = reader;
    }

    private UserIdentifier Caller => AbpSession.ToUserIdentifier();

    public async Task<PagedResultDto<NoticeDto>> GetAllAsync(PagedRequestDto input)
    {
        return await _reader.GetAsync(Caller, await IsPatientAsync(), input.SkipCount, input.MaxResultCount);
    }

    public async Task<int> GetUnreadCountAsync()
    {
        return await _notices.CountUnreadAsync(Caller, await IsPatientAsync());
    }

    public Task MarkReadAsync(EntityDto<Guid> input)
    {
        return _notices.MarkReadAsync(Caller, input.Id);
    }

    public Task MarkAllReadAsync()
    {
        return _notices.MarkReadAsync(Caller, null);
    }

    private async Task<bool> IsPatientAsync()
    {
        return (await GetCurrentUserAsync()).UserType == UserType.Patient;
    }
}

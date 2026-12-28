using Abp;
using Abp.Application.Services.Dto;
using Abp.Dependency;
using Abp.Localization;
using Nabda.Notifications.Dto;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Notifications;

/// <summary>Puts notices into words, for the portal and for the account of a patient.</summary>
public class NoticeReader : ITransientDependency
{
    private readonly UserNotices _notices;
    private readonly ILocalizationManager _localization;

    public NoticeReader(UserNotices notices, ILocalizationManager localization)
    {
        _notices = notices;
        _localization = localization;
    }

    public async Task<PagedResultDto<NoticeDto>> GetAsync(UserIdentifier user, bool isPatient, int skip, int max)
    {
        var (total, items) = await _notices.GetAsync(user, isPatient, skip, max);

        return new PagedResultDto<NoticeDto>(total, items.Select(ToDto).ToList());
    }

    private NoticeDto ToDto(UserNotice notice)
    {
        return new NoticeDto
        {
            Id = notice.Id,
            Kind = notice.Kind,
            Title = L(Notices.TitleOf(notice.Kind)),
            Number = notice.Data.Number,
            Date = notice.Data.Date,
            Time = notice.Data.Time,
            Doctor = notice.Data.Doctor,
            Document = notice.Data.Document == null ? null : L($"DocumentType_{notice.Data.Document}"),
            TargetId = notice.Data.TargetId,
            CreationTime = notice.CreationTime,
            IsRead = notice.IsRead
        };
    }

    private string L(string name)
    {
        return _localization.GetString(NabdaConsts.LocalizationSourceName, name);
    }
}

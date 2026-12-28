using Abp;
using Abp.Authorization;
using Abp.Configuration.Startup;
using Abp.Dependency;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Notifications;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Transactions;

namespace Nabda.Notifications;

/// <param name="Kind">As the reader may see it.</param>
public record UserNotice(Guid Id, string Kind, NoticeData Data, DateTime CreationTime, bool IsRead);

/// <summary>
/// The notices that a user reads in the portal, or a patient in their account. They are in the tables of ABP. Its
/// publisher is not used, because it would write a second notice when the outbox handles a message again.
/// </summary>
public class UserNotices : DomainService
{
    /// <summary>More than this are only shown as "more".</summary>
    public const int MaxCounted = 100;

    private readonly IRepository<TenantNotificationInfo, Guid> _notices;
    private readonly IRepository<UserNotificationInfo, Guid> _userNotices;
    private readonly IPermissionChecker _permissions;
    private readonly INotificationConfiguration _configuration;
    private readonly IIocResolver _iocResolver;

    public UserNotices(
        IRepository<TenantNotificationInfo, Guid> notices,
        IRepository<UserNotificationInfo, Guid> userNotices,
        IPermissionChecker permissions,
        INotificationConfiguration configuration,
        IIocResolver iocResolver)
    {
        _notices = notices;
        _userNotices = userNotices;
        _permissions = permissions;
        _configuration = configuration;
        _iocResolver = iocResolver;
    }

    /// <summary>Saves it for these users of one clinic, or of none, and tells those who are online.</summary>
    /// <param name="messageId">Of the outbox. The same message writes only one notice.</param>
    public async Task SendAsync(
        long messageId, string name, int? tenantId, IReadOnlyCollection<long> userIds, NoticeData data)
    {
        if (userIds.Count == 0)
        {
            return;
        }

        var notice = new TenantNotificationInfo(ToId(messageId), tenantId, new NotificationInfo(Guid.NewGuid())
        {
            NotificationName = name, Data = data.ToJson(), Severity = NotificationSeverity.Info
        }) { CreationTime = Clock.Now };
        var rows = userIds.Select(id => new UserNotificationInfo(Guid.NewGuid())
        {
            TenantId = tenantId, UserId = id, TenantNotificationId = notice.Id, State = UserNotificationState.Unread,
            CreationTime = notice.CreationTime
        }).ToList();

        using (var unitOfWork = UnitOfWorkManager.Begin(TransactionScopeOption.RequiresNew))
        using (CurrentUnitOfWork.SetTenantId(tenantId))
        {
            // Two servers with the same message meet at the primary key, and the later one comes here again
            if (await _notices.CountAsync(n => n.Id == notice.Id) > 0)
            {
                return;
            }

            await _notices.InsertAsync(notice);
            await CurrentUnitOfWork.SaveChangesAsync();
            foreach (var row in rows)
            {
                await _userNotices.InsertAsync(row);
            }

            await unitOfWork.CompleteAsync();
        }

        await TellOnlineAsync(name, rows);
    }

    /// <summary>Latest first.</summary>
    public async Task<(int Total, List<UserNotice> Items)> GetAsync(UserIdentifier user, bool isPatient, int skip, int max)
    {
        using var unitOfWork = UnitOfWorkManager.Begin();
        using var tenant = CurrentUnitOfWork.SetTenantId(user.TenantId);
        var shown = await GetShownAsync(user, isPatient);
        var query = await QueryAsync(user, shown.Keys);
        var rows = await query.OrderByDescending(r => r.Row.CreationTime).ThenBy(r => r.Row.Id).Skip(skip).Take(max)
            .Select(r => new { r.Row.Id, r.Notice.NotificationName, r.Notice.Data, r.Row.CreationTime, r.Row.State })
            .ToListAsync();
        var total = await query.CountAsync();
        await unitOfWork.CompleteAsync();

        return (total, rows.ConvertAll(r => new UserNotice(
            r.Id, shown[r.NotificationName], NoticeData.Parse(r.Data), r.CreationTime, r.State == UserNotificationState.Read)));
    }

    /// <returns>No more than <see cref="MaxCounted"/>.</returns>
    public async Task<int> CountUnreadAsync(UserIdentifier user, bool isPatient)
    {
        using var unitOfWork = UnitOfWorkManager.Begin();
        using var tenant = CurrentUnitOfWork.SetTenantId(user.TenantId);
        var shown = await GetShownAsync(user, isPatient);
        var count = await (await QueryAsync(user, shown.Keys))
            .Where(r => r.Row.State == UserNotificationState.Unread).Take(MaxCounted).CountAsync();
        await unitOfWork.CompleteAsync();

        return count;
    }

    /// <param name="id">One notice of this user, or null for all of them.</param>
    public async Task MarkReadAsync(UserIdentifier user, Guid? id)
    {
        using var unitOfWork = UnitOfWorkManager.Begin();
        using var tenant = CurrentUnitOfWork.SetTenantId(user.TenantId);
        await (await _userNotices.GetAllAsync())
            .Where(r => r.TenantId == user.TenantId && r.UserId == user.UserId && r.State == UserNotificationState.Unread)
            .Where(r => id == null || r.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.State, UserNotificationState.Read));
        await unitOfWork.CompleteAsync();
    }

    private class Joined
    {
        public UserNotificationInfo Row { get; init; }

        public TenantNotificationInfo Notice { get; init; }
    }

    private async Task<IQueryable<Joined>> QueryAsync(UserIdentifier user, IEnumerable<string> names)
    {
        var shown = names.ToList();

        return from row in await _userNotices.GetAllAsync()
            join notice in await _notices.GetAllAsync() on row.TenantNotificationId equals notice.Id
            where row.TenantId == user.TenantId && row.UserId == user.UserId && shown.Contains(notice.NotificationName)
            select new Joined { Row = row, Notice = notice };
    }

    /// <summary>
    /// The names that this user may see, with the kind that each is for them. A permission that was taken away hides what
    /// was sent before.
    /// </summary>
    private async Task<Dictionary<string, string>> GetShownAsync(UserIdentifier user, bool isPatient)
    {
        if (isPatient)
        {
            return Notices.OfPatient.ToDictionary(n => n);
        }

        var shown = Notices.OfDoctor.ToDictionary(n => n);
        foreach (var (name, kinds) in user.TenantId == null ? Notices.OfPlatform : Notices.OfClinic)
        {
            var kind = await FindKindAsync(user, kinds);
            if (kind != null)
            {
                shown[name] = kind;
            }
        }

        return shown;
    }

    /// <returns>The first kind that the user may see, or null.</returns>
    public async Task<string> FindKindAsync(UserIdentifier user, IEnumerable<NoticeKind> kinds)
    {
        foreach (var kind in kinds)
        {
            var isAllowed = true;
            foreach (var permission in kind.Permissions)
            {
                isAllowed = isAllowed && await _permissions.IsGrantedAsync(user, permission);
            }

            if (isAllowed)
            {
                return kind.Name;
            }
        }

        return null;
    }

    /// <summary>Only that there is something new: the page asks for the text. Without it, the next page shows it.</summary>
    private async Task TellOnlineAsync(string name, List<UserNotificationInfo> rows)
    {
        var news = rows.Select(r => new UserNotification
        {
            Id = r.Id, TenantId = r.TenantId, UserId = r.UserId, State = r.State,
            Notification = new TenantNotification
            {
                Id = r.TenantNotificationId, TenantId = r.TenantId, NotificationName = name, Data = new NotificationData(),
                CreationTime = r.CreationTime
            }
        }).ToArray();

        foreach (var type in _configuration.Notifiers)
        {
            try
            {
                using var notifier = _iocResolver.ResolveAsDisposable<IRealTimeNotifier>(type);
                await notifier.Object.SendNotificationsAsync(news);
            }
            catch (Exception exception)
            {
                Logger.Warn("A new notice could not be shown at once.", exception);
            }
        }
    }

    private static Guid ToId(long messageId)
    {
        var text = "notice:" + messageId.ToString(CultureInfo.InvariantCulture);

        return new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(text)).AsSpan(0, 16));
    }
}

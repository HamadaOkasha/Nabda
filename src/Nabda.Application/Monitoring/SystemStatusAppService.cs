using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Monitoring.Dto;
using Nabda.Notifications;
using Nabda.Outbox;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Monitoring;

/// <summary>Whether the work in the background gets done. Only counts: nothing about a message or its recipient.</summary>
[AbpAuthorize(PermissionNames.Platform_Monitoring)]
public class SystemStatusAppService : NabdaAppServiceBase, ISystemStatusAppService
{
    /// <summary>Older messages are of no use to anyone now.</summary>
    private static readonly TimeSpan RetriedFor = TimeSpan.FromDays(1);

    private static readonly TimeSpan CountedFor = TimeSpan.FromDays(7);

    private readonly IOutboxMessageRepository _work;
    private readonly IRepository<NotificationLog, long> _messages;

    public SystemStatusAppService(IOutboxMessageRepository work, IRepository<NotificationLog, long> messages)
    {
        _work = work;
        _messages = messages;
    }

    public async Task<SystemStatusDto> GetAsync()
    {
        var now = Clock.Now;
        var day = now.AddDays(-1);
        var week = now - CountedFor;
        var waiting = _work.GetAll().Where(m => m.ProcessedAt == null && m.FailedAt == null && m.NextAttemptAt <= now);
        var channels = await _messages.GetAll().Where(m => m.CreationTime >= day)
            .GroupBy(m => new { m.Channel, m.Status })
            .Select(g => new { g.Key.Channel, g.Key.Status, Count = g.Count() })
            .ToListAsync();

        return new SystemStatusDto
        {
            BuiltAt = AppVersionHelper.ReleaseDate.ToUniversalTime(),
            Time = now,
            WaitingWork = await waiting.CountAsync(),
            WaitingSince = await waiting.MinAsync(m => (DateTime?)m.NextAttemptAt),
            FailedWork = await _work.CountAsync(m => m.FailedAt >= week),
            RetryableWork = await _work.CountAsync(m => m.FailedAt >= now - RetriedFor),
            Channels = channels.GroupBy(c => c.Channel).OrderBy(g => g.Key).Select(g => new ChannelStatusDto
            {
                Channel = g.Key,
                Sent = g.Where(c => c.Status == NotificationStatus.Sent).Sum(c => c.Count),
                Failed = g.Where(c => c.Status == NotificationStatus.Failed).Sum(c => c.Count)
            }).ToList()
        };
    }

    /// <summary>After a fault has been repaired. Each handler checks again whether its message still makes sense.</summary>
    public async Task RetryFailedAsync()
    {
        var since = Clock.Now - RetriedFor;
        var failed = await _work.GetAll().Where(m => m.FailedAt >= since).OrderBy(m => m.Id)
            .Take(1000).ToListAsync();
        foreach (var message in failed)
        {
            message.FailedAt = null;
            message.Attempts = 0;
            message.NextAttemptAt = Clock.Now;
        }
    }
}

using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Runtime.Session;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Auditing;

/// <summary>
/// Writes down who read or changed medical data. The caller waits for it before it answers, in the same unit of work: if
/// it cannot be written, nothing is shown.
/// </summary>
public class SensitiveAccessRecorder : DomainService
{
    private readonly IRepository<SensitiveAccessLog, long> _log;

    public IAbpSession AbpSession { get; set; } = NullAbpSession.Instance;

    public SensitiveAccessRecorder(IRepository<SensitiveAccessLog, long> log)
    {
        _log = log;
    }

    /// <param name="at">When it happened, if not now: a device was offline.</param>
    public async Task RecordAsync(string entityType, long id, string action, DateTime? at = null)
    {
        await _log.InsertAsync(new SensitiveAccessLog
        {
            UserId = AbpSession.GetUserId(),
            TenantId = AbpSession.TenantId,
            EntityType = entityType,
            EntityId = id.ToString(CultureInfo.InvariantCulture),
            Action = action,
            CreationTime = at ?? Clock.Now
        });
        await CurrentUnitOfWork.SaveChangesAsync();
    }

    /// <summary>Like <see cref="RecordAsync"/>, but not again for what the user has done since a time.</summary>
    public async Task RecordNewAsync(string entityType, IReadOnlyCollection<long> ids, string action, DateTime since)
    {
        var (userId, tenantId) = (AbpSession.GetUserId(), AbpSession.TenantId);
        var known = (await (await _log.GetAllAsync())
                .Where(l => l.UserId == userId && l.TenantId == tenantId && l.CreationTime >= since &&
                            l.EntityType == entityType && l.Action == action)
                .Select(l => l.EntityId).ToListAsync())
            .ToHashSet();
        foreach (var id in ids.Where(id => !known.Contains(id.ToString(CultureInfo.InvariantCulture))))
        {
            await RecordAsync(entityType, id, action);
        }
    }
}

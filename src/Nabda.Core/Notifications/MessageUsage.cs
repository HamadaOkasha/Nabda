using Abp.Application.Features;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Microsoft.EntityFrameworkCore;
using Nabda.Features;
using Nabda.Timing;
using System;
using System.Globalization;
using System.Threading.Tasks;

namespace Nabda.Notifications;

/// <summary>How many messages a clinic has sent in a month, and how many its plan includes.</summary>
public class MessageUsage : DomainService
{
    private readonly IRepository<NotificationLog, long> _logs;
    private readonly IFeatureChecker _featureChecker;

    public MessageUsage(IRepository<NotificationLog, long> logs, IFeatureChecker featureChecker)
    {
        _logs = logs;
        _featureChecker = featureChecker;
    }

    /// <summary>All messages that left for this clinic, codes included, because each one costs.</summary>
    /// <param name="firstDay">The first day of the month, in Egypt.</param>
    public async Task<int> CountAsync(int tenantId, DateOnly firstDay)
    {
        var from = EgyptTime.ToUtcBoundary(firstDay.ToDateTime(TimeOnly.MinValue));
        var to = EgyptTime.ToUtcBoundary(firstDay.AddMonths(1).ToDateTime(TimeOnly.MinValue));

        return await (await _logs.GetAllAsync()).CountAsync(l =>
            l.TenantId == tenantId && l.Status == NotificationStatus.Sent && l.CreationTime >= from && l.CreationTime < to);
    }

    public async Task<int> GetAllowanceAsync(int tenantId)
    {
        return int.Parse(
            await _featureChecker.GetValueAsync(tenantId, NabdaFeatures.MaxMonthlyMessages), CultureInfo.InvariantCulture);
    }
}

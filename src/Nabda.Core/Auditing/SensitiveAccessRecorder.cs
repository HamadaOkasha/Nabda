using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Runtime.Session;
using System.Globalization;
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

    public async Task RecordAsync(string entityType, long id, string action)
    {
        await _log.InsertAsync(new SensitiveAccessLog
        {
            UserId = AbpSession.GetUserId(),
            TenantId = AbpSession.TenantId,
            EntityType = entityType,
            EntityId = id.ToString(CultureInfo.InvariantCulture),
            Action = action
        });
        await CurrentUnitOfWork.SaveChangesAsync();
    }
}

using Abp.Auditing;
using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.Notifications;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Login;
using Nabda.Bookings;
using Nabda.Notifications;
using Nabda.PublicPages;
using System;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using System.Transactions;

namespace Nabda.Data;

/// <summary>Deletes records that nothing can use any more, so that their tables do not grow for ever.</summary>
public class OldRecordsCleaner : DomainService
{
    /// <summary>Kept for a while after its end, to look into a complaint about a session.</summary>
    public static readonly TimeSpan SessionsKept = TimeSpan.FromDays(30);

    /// <summary>A visitor may have written about someone, so a closed report is not kept for ever.</summary>
    public static readonly TimeSpan ReportsKept = TimeSpan.FromDays(365);

    /// <summary>
    /// What users did and which messages were sent. Who opened medical records and documents is kept for ever:
    /// <see cref="Auditing.SensitiveAccessLog"/> is not here.
    /// </summary>
    public static readonly TimeSpan LogsKept = TimeSpan.FromDays(2 * 365);

    /// <summary>By then everything a notice tells is long over.</summary>
    public static readonly TimeSpan NoticesKept = TimeSpan.FromDays(90);

    private const int BatchSize = 1000;

    private readonly IRepository<IdempotencyRecord, long> _requests;
    private readonly IRepository<LoginTicket, long> _tickets;
    private readonly IRepository<RefreshToken, long> _tokens;
    private readonly IRepository<PageReport, long> _reports;
    private readonly IRepository<AuditLog, long> _audit;
    private readonly IRepository<NotificationLog, long> _messages;
    private readonly IRepository<UserNotificationInfo, Guid> _userNotices;
    private readonly IRepository<TenantNotificationInfo, Guid> _notices;

    public OldRecordsCleaner(
        IRepository<IdempotencyRecord, long> requests,
        IRepository<LoginTicket, long> tickets,
        IRepository<RefreshToken, long> tokens,
        IRepository<PageReport, long> reports,
        IRepository<AuditLog, long> audit,
        IRepository<NotificationLog, long> messages,
        IRepository<UserNotificationInfo, Guid> userNotices,
        IRepository<TenantNotificationInfo, Guid> notices)
    {
        _requests = requests;
        _tickets = tickets;
        _tokens = tokens;
        _reports = reports;
        _audit = audit;
        _messages = messages;
        _userNotices = userNotices;
        _notices = notices;
    }

    public async Task RunAsync()
    {
        var now = Clock.Now;
        var endedBefore = now - SessionsKept;
        await DeleteAsync(_requests, r => r.ExpiresAt < now);
        await DeleteAsync(_tickets, t => t.ExpiresAt < now);
        // All tokens of a session end together, so a used token is still recognised for as long as the session could live
        await DeleteAsync(_tokens, t => t.FamilyExpiresAt < endedBefore);
        var closedBefore = now - ReportsKept;
        await DeleteAsync(_reports, r => r.ClosedAt < closedBefore);
        var loggedBefore = now - LogsKept;
        await DeleteAsync(_audit, l => l.ExecutionTime < loggedBefore);
        await DeleteAsync(_messages, m => m.CreationTime < loggedBefore);
        var toldBefore = now - NoticesKept;
        await DeleteAsync(_userNotices, n => n.CreationTime < toldBefore);
        await DeleteAsync(_notices, n => n.CreationTime < toldBefore);
    }

    /// <summary>In small parts, because one large deletion would lock the table for everyone.</summary>
    private async Task DeleteAsync<T, TKey>(IRepository<T, TKey> repository, Expression<Func<T, bool>> isOld)
        where T : class, IEntity<TKey>
    {
        int count;
        do
        {
            using var unitOfWork = UnitOfWorkManager.Begin(TransactionScopeOption.RequiresNew);
            // The log of what users did has a tenant, and that of every clinic grows
            using var allClinics = UnitOfWorkManager.Current.DisableFilter(AbpDataFilters.MayHaveTenant);
            count = await repository.GetAll().Where(isOld).OrderBy(r => r.Id).Take(BatchSize).ExecuteDeleteAsync();
            await unitOfWork.CompleteAsync();
        } while (count == BatchSize);
    }
}

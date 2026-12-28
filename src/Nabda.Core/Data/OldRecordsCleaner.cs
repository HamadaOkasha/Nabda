using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Login;
using Nabda.Bookings;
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

    private const int BatchSize = 1000;

    private readonly IRepository<IdempotencyRecord, long> _requests;
    private readonly IRepository<LoginTicket, long> _tickets;
    private readonly IRepository<RefreshToken, long> _tokens;
    private readonly IRepository<PageReport, long> _reports;

    public OldRecordsCleaner(
        IRepository<IdempotencyRecord, long> requests,
        IRepository<LoginTicket, long> tickets,
        IRepository<RefreshToken, long> tokens,
        IRepository<PageReport, long> reports)
    {
        _requests = requests;
        _tickets = tickets;
        _tokens = tokens;
        _reports = reports;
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
    }

    /// <summary>In small parts, because one large deletion would lock the table for everyone.</summary>
    private async Task DeleteAsync<T>(IRepository<T, long> repository, Expression<Func<T, bool>> isOld)
        where T : class, IEntity<long>
    {
        int count;
        do
        {
            using var unitOfWork = UnitOfWorkManager.Begin(TransactionScopeOption.RequiresNew);
            count = await repository.GetAll().Where(isOld).OrderBy(r => r.Id).Take(BatchSize).ExecuteDeleteAsync();
            await unitOfWork.CompleteAsync();
        } while (count == BatchSize);
    }
}

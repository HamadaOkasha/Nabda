using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Login;
using Nabda.Bookings;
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

    private const int BatchSize = 1000;

    private readonly IRepository<IdempotencyRecord, long> _requests;
    private readonly IRepository<LoginTicket, long> _tickets;
    private readonly IRepository<RefreshToken, long> _tokens;

    public OldRecordsCleaner(
        IRepository<IdempotencyRecord, long> requests,
        IRepository<LoginTicket, long> tickets,
        IRepository<RefreshToken, long> tokens)
    {
        _requests = requests;
        _tickets = tickets;
        _tokens = tokens;
    }

    public async Task RunAsync()
    {
        var now = Clock.Now;
        var endedBefore = now - SessionsKept;
        await DeleteAsync(_requests, r => r.ExpiresAt < now);
        await DeleteAsync(_tickets, t => t.ExpiresAt < now);
        // All tokens of a session end together, so a used token is still recognised for as long as the session could live
        await DeleteAsync(_tokens, t => t.FamilyExpiresAt < endedBefore);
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

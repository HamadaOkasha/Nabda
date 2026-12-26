using Abp.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Nabda.Outbox;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.EntityFrameworkCore.Repositories;

public class OutboxMessageRepository : NabdaRepositoryBase<OutboxMessage, long>, IOutboxMessageRepository
{
    public OutboxMessageRepository(IDbContextProvider<NabdaDbContext> dbContextProvider)
        : base(dbContextProvider)
    {
    }

    public async Task<List<OutboxMessage>> ClaimBatchAsync(Guid claimId, DateTime now, DateTime lockedUntil, int maxCount)
    {
        var context = await GetContextAsync();

        // UPDLOCK and READPAST make concurrent claims take different rows instead of waiting or taking the same.
        // Reading in index order locks only the rows taken. A scan and sort would lock every due row.
        return await context.OutboxMessages
            .FromSql($"""
                WITH Due AS (
                    SELECT TOP ({maxCount}) *
                    FROM OutboxMessages WITH (UPDLOCK, READPAST, ROWLOCK, INDEX(IX_OutboxMessages_NextAttemptAt))
                    WHERE ProcessedAt IS NULL AND FailedAt IS NULL
                        AND NextAttemptAt <= {now} AND (LockedUntil IS NULL OR LockedUntil <= {now})
                    ORDER BY NextAttemptAt
                )
                UPDATE Due SET ClaimId = {claimId}, LockedUntil = {lockedUntil}
                OUTPUT inserted.*
                """)
            .AsNoTracking()
            .ToListAsync();
    }

    public async Task<bool> SaveIfClaimedAsync(OutboxMessage message, Guid claimId)
    {
        var context = await GetContextAsync();

        var updated = await context.OutboxMessages
            .Where(m => m.Id == message.Id && m.ClaimId == claimId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(m => m.Attempts, message.Attempts)
                .SetProperty(m => m.NextAttemptAt, message.NextAttemptAt)
                .SetProperty(m => m.LockedUntil, message.LockedUntil)
                .SetProperty(m => m.ClaimId, message.ClaimId)
                .SetProperty(m => m.ProcessedAt, message.ProcessedAt)
                .SetProperty(m => m.FailedAt, message.FailedAt)
                .SetProperty(m => m.LastError, message.LastError));

        return updated == 1;
    }
}

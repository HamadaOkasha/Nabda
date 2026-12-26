using Abp.Domain.Repositories;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nabda.Outbox;

public interface IOutboxMessageRepository : IRepository<OutboxMessage, long>
{
    /// <summary>
    /// Claims up to <paramref name="maxCount"/> due messages in one statement, skipping rows that another
    /// worker is claiming. Needs a ReadCommitted transaction, which should be committed right away.
    /// </summary>
    Task<List<OutboxMessage>> ClaimBatchAsync(Guid claimId, DateTime now, DateTime lockedUntil, int maxCount);

    /// <summary>
    /// Writes the processing state of the message, unless another claim has taken it over.
    /// </summary>
    /// <returns>False if <paramref name="claimId"/> no longer holds the message.</returns>
    Task<bool> SaveIfClaimedAsync(OutboxMessage message, Guid claimId);
}

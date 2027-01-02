using Abp.Dependency;
using Abp.Domain.Repositories;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Timing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Payments;

/// <summary>
/// What the accounts of the current clinic received this month, and so which of them patients see. Nothing is stored: an
/// account comes back by itself in the next month, and one that the clinic paused stays paused. Call it in a unit of work.
/// </summary>
public class PaymentAccountUsage : ITransientDependency
{
    /// <summary>From this part of the limit, the clinic is warned.</summary>
    private const decimal NearLimit = 0.8m;

    private readonly IRepository<ClinicPaymentAccount> _accounts;
    private readonly IRepository<AppointmentPayment, long> _payments;

    public PaymentAccountUsage(
        IRepository<ClinicPaymentAccount> accounts, IRepository<AppointmentPayment, long> payments)
    {
        _accounts = accounts;
        _payments = payments;
    }

    public static bool IsReached(ClinicPaymentAccount account, decimal used)
    {
        return used >= account.MonthlyLimit;
    }

    public static bool IsNear(ClinicPaymentAccount account, decimal used)
    {
        return used >= account.MonthlyLimit * NearLimit && !IsReached(account, used);
    }

    /// <summary>
    /// What the clinic accepted this month, in Egypt. It counts in the month in which it was sent, and a refund takes
    /// nothing off: the money did come in.
    /// </summary>
    /// <returns>Without the accounts that received nothing.</returns>
    public async Task<Dictionary<int, decimal>> GetUsedAsync(IReadOnlyCollection<int> accountIds)
    {
        if (accountIds.Count == 0)
        {
            return new Dictionary<int, decimal>();
        }

        var today = EgyptTime.Today(Clock.Now);
        var month = new DateTime(today.Year, today.Month, 1);
        var from = EgyptTime.ToUtcBoundary(month);
        var to = EgyptTime.ToUtcBoundary(month.AddMonths(1));

        return await (await _payments.GetAllAsync())
            .Where(p => p.PaymentAccountId != null && accountIds.Contains(p.PaymentAccountId.Value) &&
                p.Status == AppointmentPaymentReview.Accepted && p.CreationTime >= from && p.CreationTime < to)
            .GroupBy(p => p.PaymentAccountId.Value)
            .Select(g => new { g.Key, Sum = g.Sum(p => p.Amount) })
            .ToDictionaryAsync(g => g.Key, g => g.Sum);
    }

    /// <summary>Where patients can send money now: not paused, and below the limit.</summary>
    public async Task<List<ClinicPaymentAccount>> GetVisibleAsync()
    {
        var accounts = await (await _accounts.GetAllAsync()).AsNoTracking()
            .Where(a => a.IsActive).OrderBy(a => a.Id).Take(ClinicPaymentAccount.MaxCount).ToListAsync();
        var used = await GetUsedAsync(accounts.Where(a => a.MonthlyLimit != null).Select(a => a.Id).ToList());

        return accounts.Where(a => !IsReached(a, used.GetValueOrDefault(a.Id))).ToList();
    }
}

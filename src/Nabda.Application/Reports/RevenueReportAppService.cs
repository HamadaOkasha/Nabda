using Abp.Authorization;
using Abp.Domain.Repositories;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Reports.Dto;
using Nabda.Subscriptions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Reports;

/// <summary>What the doctors paid to Nabda in one year. Free time counts as a payment of nothing, so it is left out.</summary>
[AbpAuthorize(PermissionNames.Platform_Reports)]
public class RevenueReportAppService : NabdaAppServiceBase, IRevenueReportAppService
{
    private readonly IRepository<PlatformPayment, long> _payments;
    private readonly IRepository<PlatformRefund, long> _refunds;
    private readonly IRepository<SubscriptionPlan> _plans;

    public RevenueReportAppService(
        IRepository<PlatformPayment, long> payments,
        IRepository<PlatformRefund, long> refunds,
        IRepository<SubscriptionPlan> plans)
    {
        _payments = payments;
        _refunds = refunds;
        _plans = plans;
    }

    public async Task<RevenueReportDto> GetAsync(GetRevenueInput input)
    {
        var start = new DateOnly(input.Year, 1, 1);
        var end = start.AddYears(1);
        // One row for each month, plan and method: few, however many payments there are
        var paid = await _payments.GetAll()
            .Where(p => p.PaidOn >= start && p.PaidOn < end && p.Amount > 0)
            .GroupBy(p => new { p.PaidOn.Month, p.PlanId, p.Method })
            .Select(g => new { g.Key.Month, g.Key.PlanId, g.Key.Method, Count = g.Count(), Amount = g.Sum(p => p.Amount) })
            .ToListAsync();
        var refunded = await _refunds.GetAll()
            .Where(r => r.RefundedOn >= start && r.RefundedOn < end)
            .GroupBy(r => r.RefundedOn.Month)
            .Select(g => new { Month = g.Key, Amount = g.Sum(r => r.Amount) })
            .ToDictionaryAsync(g => g.Month, g => g.Amount);
        var planIds = paid.Select(p => p.PlanId).Distinct().ToList();
        var plans = await _plans.GetAll().Where(p => planIds.Contains(p.Id)).OrderBy(p => p.SortOrder).ToListAsync();

        return new RevenueReportDto
        {
            Paid = paid.Sum(p => p.Amount),
            Refunded = refunded.Values.Sum(),
            Months = Enumerable.Range(1, 12).Select(month => new RevenueMonthDto
            {
                Month = month,
                Payments = paid.Where(p => p.Month == month).Sum(p => p.Count),
                Paid = paid.Where(p => p.Month == month).Sum(p => p.Amount),
                Refunded = refunded.GetValueOrDefault(month)
            }).ToList(),
            Plans = plans.Select(plan => new RevenuePlanDto
            {
                NameAr = plan.NameAr,
                NameEn = plan.Name,
                Payments = paid.Where(p => p.PlanId == plan.Id).Sum(p => p.Count),
                Paid = paid.Where(p => p.PlanId == plan.Id).Sum(p => p.Amount)
            }).ToList(),
            Methods = paid.GroupBy(p => p.Method).OrderBy(g => g.Key).Select(g => new RevenueMethodDto
            {
                Method = g.Key, Payments = g.Sum(p => p.Count), Paid = g.Sum(p => p.Amount)
            }).ToList()
        };
    }
}

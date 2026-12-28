using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Doctors;
using Nabda.Reports.Dto;
using Nabda.Subscriptions;
using Nabda.Timing;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Reports;

/// <summary>Only counts and sums: nothing about a patient or an appointment.</summary>
[AbpAuthorize(PermissionNames.Platform_Dashboard)]
public class PlatformDashboardAppService : NabdaAppServiceBase, IPlatformDashboardAppService
{
    private readonly IRepository<Doctor> _doctors;
    private readonly IRepository<DoctorApplication> _applications;
    private readonly IRepository<Subscription> _subscriptions;
    private readonly IRepository<SubscriptionPeriod, long> _periods;
    private readonly IRepository<SubscriptionPlan> _plans;
    private readonly IRepository<PlatformPayment, long> _payments;
    private readonly IRepository<PaymentRequest, long> _requests;
    private readonly IRepository<PlatformRefund, long> _refunds;

    public PlatformDashboardAppService(
        IRepository<Doctor> doctors,
        IRepository<DoctorApplication> applications,
        IRepository<Subscription> subscriptions,
        IRepository<SubscriptionPeriod, long> periods,
        IRepository<SubscriptionPlan> plans,
        IRepository<PlatformPayment, long> payments,
        IRepository<PaymentRequest, long> requests,
        IRepository<PlatformRefund, long> refunds)
    {
        _doctors = doctors;
        _applications = applications;
        _subscriptions = subscriptions;
        _periods = periods;
        _plans = plans;
        _payments = payments;
        _requests = requests;
        _refunds = refunds;
    }

    public async Task<PlatformDashboardDto> GetAsync()
    {
        var today = EgyptTime.Today(Clock.Now);
        var month = new DateOnly(today.Year, today.Month, 1);
        var monthStart = EgyptTime.ToUtcBoundary(month.ToDateTime(TimeOnly.MinValue));
        var nextMonth = month.AddMonths(1);
        var active = _subscriptions.GetAll().Where(s => s.State == SubscriptionState.Active && s.PeriodEnd >= today);
        var plans = await active.GroupBy(s => s.PlanId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync();
        var planIds = plans.Select(p => p.Key).ToList();
        var names = await _plans.GetAll().Where(p => planIds.Contains(p.Id)).OrderBy(p => p.SortOrder).ToListAsync();

        return new PlatformDashboardDto
        {
            Doctors = await _doctors.CountAsync(),
            NewDoctorsThisMonth = await _doctors.CountAsync(d => d.CreationTime >= monthStart),
            WaitingForLicense = await _applications.CountAsync(a => a.Status == ApplicationStatus.LicenseReview),
            WithoutSubscription = await _applications.CountAsync(a =>
                a.Status == ApplicationStatus.Published || a.Status == ApplicationStatus.PaymentUnderReview),
            WaitingForApproval = await _subscriptions.CountAsync(s => s.State == SubscriptionState.PendingApproval),
            ActiveSubscriptions = plans.Sum(p => p.Count),
            EndedSubscriptions = await _subscriptions.CountAsync(s =>
                s.State == SubscriptionState.Active && s.PeriodEnd < today),
            SuspendedDoctors = await _doctors.CountAsync(d => d.AccountStatus == AccountStatus.Suspended),
            MonthlyRevenue = await GetMonthlyRevenueAsync(today),
            PaidThisMonth = await _payments.GetAll()
                .Where(p => p.PaidOn >= month && p.PaidOn < nextMonth).SumAsync(p => p.Amount)
                - await _refunds.GetAll()
                    .Where(r => r.RefundedOn >= month && r.RefundedOn < nextMonth).SumAsync(r => r.Amount),
            RefundsDue = await (
                from payment in _payments.GetAll()
                join doctor in _doctors.GetAll() on payment.DoctorId equals doctor.Id
                where doctor.VerificationStatus == VerificationStatus.Rejected && payment.Amount > 0 &&
                      !_refunds.GetAll().Any(r => r.PlatformPaymentId == payment.Id)
                select payment.Id).CountAsync(),
            WaitingPayments = await _requests.CountAsync(r => r.Status == PaymentRequestStatus.Pending),
            Plans = names.Select(p => new PlanCountDto
            {
                NameAr = p.NameAr, NameEn = p.Name, Count = plans.Single(c => c.Key == p.Id).Count
            }).ToList()
        };
    }

    /// <summary>From what was paid for the time that contains today, so a changed price of a plan does not matter.</summary>
    private async Task<decimal> GetMonthlyRevenueAsync(DateOnly today)
    {
        var paid = await (
            from period in _periods.GetAll()
            join payment in _payments.GetAll() on period.PaymentId equals payment.Id
            where period.StartDate <= today && period.EndDate >= today && payment.Months > 0
            select new { payment.Amount, payment.Months }).ToListAsync();

        return Math.Round(paid.Sum(p => p.Amount / p.Months), 2);
    }
}

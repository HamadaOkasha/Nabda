using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.Linq.Extensions;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Doctors;
using Nabda.Subscriptions.Dto;
using Nabda.Timing;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Subscriptions;

/// <summary>For platform staff: the transfers that doctors reported, to compare with the money received.</summary>
[AbpAuthorize(PermissionNames.Platform_Payments_Confirm)]
public class PaymentRequestAppService : NabdaAppServiceBase, IPaymentRequestAppService
{
    private readonly PaymentRequestManager _requestManager;
    private readonly IRepository<PaymentRequest, long> _requests;
    private readonly IRepository<Doctor> _doctors;
    private readonly IRepository<Subscription> _subscriptions;
    private readonly IRepository<SubscriptionPlan> _plans;

    public PaymentRequestAppService(
        PaymentRequestManager requestManager,
        IRepository<PaymentRequest, long> requests,
        IRepository<Doctor> doctors,
        IRepository<Subscription> subscriptions,
        IRepository<SubscriptionPlan> plans)
    {
        _requestManager = requestManager;
        _requests = requests;
        _doctors = doctors;
        _subscriptions = subscriptions;
        _plans = plans;
    }

    public async Task<PagedResultDto<PaymentRequestDto>> GetAllAsync(GetPaymentRequestsInput input)
    {
        var query =
            from request in _requests.GetAll()
            join doctor in _doctors.GetAll() on request.DoctorId equals doctor.Id
            join plan in _plans.GetAll() on request.PlanId equals plan.Id
            join s in _subscriptions.GetAll() on doctor.TenantId equals (int?)s.TenantId into subscriptions
            from subscription in subscriptions.DefaultIfEmpty()
            join p in _plans.GetAll() on subscription.PlanId equals p.Id into currentPlans
            from currentPlan in currentPlans.DefaultIfEmpty()
            where request.Status == input.Status
            select new { request, doctor, plan, subscription, currentPlan };

        var today = EgyptTime.Today(Clock.Now);
        var totalCount = await query.CountAsync();
        var ordered = input.Status == PaymentRequestStatus.Pending
            ? query.OrderBy(r => r.request.Id)
            : query.OrderByDescending(r => r.request.Id);
        var rows = await ordered.PageBy(input).ToListAsync();

        return new PagedResultDto<PaymentRequestDto>(totalCount, rows.Select(r => PaymentRequestMapper.Fill(
            new PaymentRequestDto
            {
                Id = r.request.Id,
                RowVersion = r.request.RowVersion,
                DoctorName = r.doctor.FullName,
                IsFirst = r.doctor.TenantId == null,
                PlanId = r.plan.Id,
                CurrentPlanId = r.currentPlan?.Id,
                CurrentPlanNameAr = r.currentPlan?.NameAr,
                CurrentPlanNameEn = r.currentPlan?.Name,
                MonthsToTopUp = r.subscription == null
                    ? 0 : ClinicActivationManager.GetMonthsToTopUp(r.subscription, today),
                ExpectedAmount = r.plan.MonthlyPrice * r.request.Months + (r.subscription == null
                    ? 0 : ClinicActivationManager.GetTopUp(r.subscription, r.currentPlan, r.plan, today))
            },
            r.request,
            r.plan)).ToList());
    }

    // The manager runs each of these in its own transaction.
    [UnitOfWork(IsDisabled = true)]
    public virtual Task ConfirmAsync(ConfirmPaymentRequestInput input)
    {
        return _requestManager.ConfirmAsync(input.Id, input.RowVersion, input.Payment.ToDetails());
    }

    [UnitOfWork(IsDisabled = true)]
    public virtual Task RejectAsync(RejectPaymentRequestInput input)
    {
        return _requestManager.RejectAsync(input.Id, input.RowVersion, input.Reason);
    }
}

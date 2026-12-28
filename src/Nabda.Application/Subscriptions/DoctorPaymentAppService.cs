using Abp.Auditing;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Runtime.Session;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Configuration;
using Nabda.Doctors;
using Nabda.Subscriptions.Dto;
using Nabda.Timing;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Subscriptions;

/// <summary>
/// The signed-in doctor's own payments to Nabda, before and after there is a clinic. It takes no ID: an account without
/// a doctor profile, such as a receptionist, gets 404. The receipt is uploaded through DoctorUploadController.
/// </summary>
[AbpAuthorize]
[DisableAuditing]
public class DoctorPaymentAppService : NabdaAppServiceBase, IDoctorPaymentAppService
{
    private readonly DoctorApplicationManager _applicationManager;
    private readonly PlanLimits _limits;
    private readonly IRepository<PaymentRequest, long> _requests;
    private readonly IRepository<PlatformPayment, long> _payments;
    private readonly IRepository<Subscription> _subscriptions;
    private readonly IRepository<SubscriptionPlan> _plans;

    public DoctorPaymentAppService(
        DoctorApplicationManager applicationManager,
        PlanLimits limits,
        IRepository<PaymentRequest, long> requests,
        IRepository<PlatformPayment, long> payments,
        IRepository<Subscription> subscriptions,
        IRepository<SubscriptionPlan> plans)
    {
        _applicationManager = applicationManager;
        _limits = limits;
        _requests = requests;
        _payments = payments;
        _subscriptions = subscriptions;
        _plans = plans;
    }

    public async Task<PaymentOptionsDto> GetAsync()
    {
        var (doctor, application) = await _applicationManager.GetAsync(AbpSession.GetUserId());
        var subscription = doctor.TenantId == null
            ? null
            : await _subscriptions.SingleAsync(s => s.TenantId == doctor.TenantId);
        var last = await _requests.GetAll()
            .Where(r => r.DoctorId == doctor.Id).OrderByDescending(r => r.Id).FirstOrDefaultAsync();
        if (last?.Status == PaymentRequestStatus.Rejected &&
            await _payments.GetAll().AnyAsync(p => p.DoctorId == doctor.Id && p.CreationTime > last.ReviewedAt))
        {
            last = null; // Settled by hand
        }

        var today = EgyptTime.Today(Clock.Now);
        var isActive = doctor.AccountStatus == AccountStatus.Active;
        var plans = await _plans.GetAll().OrderBy(p => p.SortOrder).ThenBy(p => p.Id).ToListAsync();

        var shown = new List<PlanDto>();
        foreach (var plan in plans.Where(p => p.IsActive || p.Id == subscription?.PlanId))
        {
            shown.Add(await PlanDto.FromAsync(plan, _limits));
        }

        var lowerFrom = subscription?.PeriodEnd?.AddDays(-ClinicActivationManager.DaysToLowerPlan);

        return new PaymentOptionsDto
        {
            Plans = shown,
            CurrentPlanId = subscription?.PlanId,
            LowerPlansFrom = lowerFrom > today ? lowerFrom : null,
            MonthsToTopUp = subscription == null ? 0 : ClinicActivationManager.GetMonthsToTopUp(subscription, today),
            IsAccountActive = isActive,
            Instructions = new PaymentInstructionsDto
            {
                TextAr = await SettingManager.GetSettingValueForApplicationAsync(AppSettingNames.PaymentInstructionsAr),
                TextEn = await SettingManager.GetSettingValueForApplicationAsync(AppSettingNames.PaymentInstructionsEn)
            },
            CanSend = isActive && last?.Status != PaymentRequestStatus.Pending && (subscription == null
                ? application.Status == ApplicationStatus.Published
                : subscription.State == SubscriptionState.Active),
            LastRequest = last == null ? null : PaymentRequestMapper.Fill(
                new SentPaymentDto(), last, plans.Single(p => p.Id == last.PlanId))
        };
    }
}

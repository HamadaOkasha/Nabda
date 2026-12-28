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
using Nabda.Text;
using Nabda.Timing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Subscriptions;

/// <summary>For platform staff, after a doctor has paid outside the system.</summary>
[AbpAuthorize(
    PermissionNames.Platform_Payments, PermissionNames.Platform_Payments_Confirm,
    PermissionNames.Platform_Doctors_Approve, PermissionNames.Platform_Doctors_Hide, PermissionNames.Platform_Tenants,
    PermissionNames.Platform_Refunds)]
public class ClinicActivationAppService : NabdaAppServiceBase, IClinicActivationAppService
{
    private readonly ClinicActivationManager _activationManager;
    private readonly IRepository<Doctor> _doctors;
    private readonly IRepository<DoctorApplication> _applications;
    private readonly IRepository<Subscription> _subscriptions;
    private readonly IRepository<SubscriptionPlan> _plans;
    private readonly IRepository<PaymentRequest, long> _requests;
    private readonly IRepository<PlatformPayment, long> _payments;
    private readonly IRepository<PlatformRefund, long> _refunds;

    public ClinicActivationAppService(
        ClinicActivationManager activationManager,
        IRepository<Doctor> doctors,
        IRepository<DoctorApplication> applications,
        IRepository<Subscription> subscriptions,
        IRepository<SubscriptionPlan> plans,
        IRepository<PaymentRequest, long> requests,
        IRepository<PlatformPayment, long> payments,
        IRepository<PlatformRefund, long> refunds)
    {
        _activationManager = activationManager;
        _doctors = doctors;
        _applications = applications;
        _subscriptions = subscriptions;
        _plans = plans;
        _requests = requests;
        _payments = payments;
        _refunds = refunds;
    }

    public async Task<PagedResultDto<ClinicDto>> GetAllAsync(GetClinicsInput input)
    {
        var today = EgyptTime.Today(Clock.Now);
        var keyword = ArabicText.Normalize(input.Keyword);
        var published = new[]
        {
            ApplicationStatus.Published, ApplicationStatus.PaymentUnderReview, ApplicationStatus.Completed
        };

        var query =
            from application in _applications.GetAll()
            join doctor in _doctors.GetAll() on application.DoctorId equals doctor.Id
            join s in _subscriptions.GetAll() on doctor.TenantId equals (int?)s.TenantId into subscriptions
            from subscription in subscriptions.DefaultIfEmpty()
            join p in _plans.GetAll() on subscription.PlanId equals p.Id into plans
            from plan in plans.DefaultIfEmpty()
            where published.Contains(application.Status)
            select new { application, doctor, subscription, plan };

        query = query
            .WhereIf(!string.IsNullOrEmpty(keyword), r => r.doctor.NormalizedName.Contains(keyword))
            .WhereIf(input.Stage == ClinicStage.WaitingForPayment, r => r.subscription == null)
            .WhereIf(input.Stage == ClinicStage.WaitingForApproval, r =>
                r.subscription.State == SubscriptionState.PendingApproval)
            .WhereIf(input.Stage == ClinicStage.Rejected, r => r.subscription.State == SubscriptionState.Cancelled)
            .WhereIf(input.Stage == ClinicStage.Active, r => r.subscription.PeriodEnd >= today)
            .WhereIf(input.Stage == ClinicStage.Expired, r => r.subscription.PeriodEnd < today);

        var totalCount = await query.CountAsync();
        // Those that end first are on top, after those that wait
        var rows = await query.OrderBy(r => r.subscription.PeriodEnd).ThenBy(r => r.doctor.Id).PageBy(input).ToListAsync();
        var doctorIds = rows.Select(r => r.doctor.Id).ToList();
        var withRequest = await _requests.GetAll()
            .Where(r => r.Status == PaymentRequestStatus.Pending && doctorIds.Contains(r.DoctorId))
            .Select(r => r.DoctorId)
            .ToListAsync();
        var rejectedIds = rows.Where(r => r.doctor.VerificationStatus == VerificationStatus.Rejected)
            .Select(r => r.doctor.Id).ToList();
        // One payment each, as a rule. If there are more, they are returned one after the other, the oldest first
        var due = (await _payments.GetAll()
                .Where(p => rejectedIds.Contains(p.DoctorId) && p.Amount > 0 &&
                            !_refunds.GetAll().Any(r => r.PlatformPaymentId == p.Id))
                .OrderBy(p => p.Id)
                .Select(p => new { p.DoctorId, p.Amount })
                .ToListAsync())
            .GroupBy(p => p.DoctorId)
            .ToDictionary(p => p.Key, p => (decimal?)p.First().Amount);

        return new PagedResultDto<ClinicDto>(totalCount, rows.Select(r => new ClinicDto
        {
            DoctorId = r.doctor.Id,
            DoctorName = r.doctor.FullName,
            Stage = GetStage(r.subscription, today),
            AccountStatus = r.doctor.AccountStatus,
            AccountStatusReason = r.doctor.AccountStatusReason,
            IsHidden = r.doctor.HiddenAt != null,
            HiddenReason = r.doctor.HiddenReason,
            VerificationStatus = r.doctor.VerificationStatus,
            RequestedTitle = r.doctor.RequestedTitle,
            ApplicationId = r.application.Id,
            ApplicationRowVersion = r.application.RowVersion,
            SubscriptionId = r.subscription?.Id,
            SubscriptionRowVersion = r.subscription?.RowVersion,
            PlanId = r.plan?.Id,
            PlanNameAr = r.plan?.NameAr,
            PlanNameEn = r.plan?.Name,
            PeriodEnd = r.subscription?.PeriodEnd,
            RefundDue = due.GetValueOrDefault(r.doctor.Id),
            MonthsToTopUp = r.subscription == null
                ? 0 : ClinicActivationManager.GetMonthsToTopUp(r.subscription, today),
            HasPaymentRequest = withRequest.Contains(r.doctor.Id)
        }).ToList());
    }

    // The manager runs each of these in its own transaction.
    [AbpAuthorize(PermissionNames.Platform_Payments_Confirm)]
    [UnitOfWork(IsDisabled = true)]
    public virtual Task ActivateAsync(ActivateClinicInput input)
    {
        return _activationManager.ActivateAsync(
            input.ApplicationId, input.RowVersion, input.PlanId, input.Payment.ToDetails());
    }

    [AbpAuthorize(PermissionNames.Platform_Doctors_Approve)]
    [UnitOfWork(IsDisabled = true)]
    public virtual Task ApproveAsync(ApproveDoctorInput input)
    {
        return _activationManager.ApproveAsync(input.ApplicationId, input.RowVersion, input.Title);
    }

    [AbpAuthorize(PermissionNames.Platform_Doctors_Approve)]
    [UnitOfWork(IsDisabled = true)]
    public virtual Task RejectAsync(RejectDoctorInput input)
    {
        return _activationManager.RejectAsync(input.ApplicationId, input.RowVersion, input.Reason);
    }

    [AbpAuthorize(PermissionNames.Platform_Refunds)]
    [UnitOfWork(IsDisabled = true)]
    public virtual Task RefundAsync(RefundDoctorInput input)
    {
        return _activationManager.RefundAsync(
            input.DoctorId, new RefundDetails(input.Method, input.ReferenceNumber, input.RefundedOn.Value, input.Note));
    }

    [AbpAuthorize(PermissionNames.Platform_Payments_Confirm)]
    [UnitOfWork(IsDisabled = true)]
    public virtual Task RenewAsync(RenewSubscriptionInput input)
    {
        return _activationManager.RenewAsync(
            input.SubscriptionId, input.RowVersion, input.PlanId, input.Payment.ToDetails());
    }

    [AbpAuthorize(PermissionNames.Platform_Tenants)]
    [UnitOfWork(IsDisabled = true)]
    public virtual Task SuspendAsync(SuspendDoctorInput input)
    {
        return _activationManager.SuspendAsync(input.DoctorId, input.Reason);
    }

    [AbpAuthorize(PermissionNames.Platform_Tenants)]
    [UnitOfWork(IsDisabled = true)]
    public virtual Task ReactivateAsync(ReactivateDoctorInput input)
    {
        return _activationManager.ReactivateAsync(input.DoctorId);
    }

    [AbpAuthorize(PermissionNames.Platform_Doctors_Hide)]
    [UnitOfWork(IsDisabled = true)]
    public virtual Task HideAsync(SuspendDoctorInput input)
    {
        return _activationManager.HideAsync(input.DoctorId, input.Reason);
    }

    [AbpAuthorize(PermissionNames.Platform_Doctors_Hide)]
    [UnitOfWork(IsDisabled = true)]
    public virtual Task ShowAsync(ReactivateDoctorInput input)
    {
        return _activationManager.ShowAsync(input.DoctorId);
    }

    internal static ClinicStage GetStage(Subscription subscription, DateOnly today)
    {
        if (subscription == null)
        {
            return ClinicStage.WaitingForPayment;
        }

        return subscription.State == SubscriptionState.Cancelled ? ClinicStage.Rejected
            : subscription.PeriodEnd == null ? ClinicStage.WaitingForApproval
            : subscription.AllowsBooking(today) ? ClinicStage.Active
            : ClinicStage.Expired;
    }
}

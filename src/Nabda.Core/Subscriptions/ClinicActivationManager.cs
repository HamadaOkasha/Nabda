using Abp.Configuration;
using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.IdentityFramework;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Login;
using Nabda.Authorization.Roles;
using Nabda.Authorization.Users;
using Nabda.Branches;
using Nabda.Doctors;
using Nabda.Features;
using Nabda.Locking;
using Nabda.MultiTenancy;
using Nabda.Notifications;
using Nabda.Outbox;
using Nabda.Scheduling;
using Nabda.Staff;
using Nabda.Timing;
using System;
using System.Linq;
using System.Threading.Tasks;
using System.Transactions;

namespace Nabda.Subscriptions;

/// <summary>
/// Turns a doctor who has paid into a clinic, starts and extends its time, and suspends it. The caller has checked the
/// permission. Each method is one transaction under the locks of the doctor, so a clinic is there completely or not at
/// all, and two staff members cannot do the same thing twice.
/// </summary>
/// <remarks>Locks: the doctor's application first, then the doctor, as everywhere.</remarks>
public class ClinicActivationManager : DomainService
{
    /// <summary>Before the end of the paid time.</summary>
    public const int DaysToLowerPlan = 7;

    private readonly DoctorApplicationManager _applicationManager;
    private readonly DoctorStatusManager _statusManager;
    private readonly DoctorReviewManager _reviewManager;
    private readonly PlatformPaymentManager _paymentManager;
    private readonly RefreshTokenManager _refreshTokenManager;
    private readonly TenantManager _tenantManager;
    private readonly RoleManager _roleManager;
    private readonly UserManager _userManager;
    private readonly IOwnedRowsMover _ownedRowsMover;
    private readonly IBranchLimit _branchLimit;
    private readonly PlanLimits _planLimits;
    private readonly StaffManager _staffManager;
    private readonly IRepository<PaymentRequest, long> _requests;
    private readonly IAppLock _appLock;
    private readonly IOutbox _outbox;
    private readonly IRepository<User, long> _users;
    private readonly IRepository<Setting, long> _userSettings;
    private readonly IRepository<Branch> _branches;
    private readonly IRepository<DoctorSettings> _doctorSettings;
    private readonly IRepository<Doctor> _doctors;
    private readonly IRepository<SubscriptionPlan> _plans;
    private readonly IRepository<Subscription> _subscriptions;
    private readonly IRepository<SubscriptionPeriod, long> _periods;
    private readonly IRepository<PlatformPayment, long> _payments;
    private readonly IRepository<PlatformRefund, long> _refunds;

    public ClinicActivationManager(
        DoctorApplicationManager applicationManager,
        DoctorStatusManager statusManager,
        DoctorReviewManager reviewManager,
        PlatformPaymentManager paymentManager,
        RefreshTokenManager refreshTokenManager,
        TenantManager tenantManager,
        RoleManager roleManager,
        UserManager userManager,
        IOwnedRowsMover ownedRowsMover,
        IBranchLimit branchLimit,
        PlanLimits planLimits,
        StaffManager staffManager,
        IRepository<PaymentRequest, long> requests,
        IAppLock appLock,
        IOutbox outbox,
        IRepository<User, long> users,
        IRepository<Setting, long> userSettings,
        IRepository<Branch> branches,
        IRepository<DoctorSettings> doctorSettings,
        IRepository<Doctor> doctors,
        IRepository<SubscriptionPlan> plans,
        IRepository<Subscription> subscriptions,
        IRepository<SubscriptionPeriod, long> periods,
        IRepository<PlatformPayment, long> payments,
        IRepository<PlatformRefund, long> refunds)
    {
        _applicationManager = applicationManager;
        _statusManager = statusManager;
        _reviewManager = reviewManager;
        _paymentManager = paymentManager;
        _refreshTokenManager = refreshTokenManager;
        _tenantManager = tenantManager;
        _roleManager = roleManager;
        _userManager = userManager;
        _ownedRowsMover = ownedRowsMover;
        _branchLimit = branchLimit;
        _planLimits = planLimits;
        _staffManager = staffManager;
        _requests = requests;
        _appLock = appLock;
        _outbox = outbox;
        _users = users;
        _userSettings = userSettings;
        _branches = branches;
        _doctorSettings = doctorSettings;
        _doctors = doctors;
        _plans = plans;
        _subscriptions = subscriptions;
        _periods = periods;
        _payments = payments;
        _refunds = refunds;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <summary>
    /// Records the first payment and creates the clinic. The doctor's account becomes that of the clinic, with the same
    /// phone and password, and must sign in again. The paid time starts later, with <see cref="ApproveAsync"/>.
    /// </summary>
    /// <param name="version">Of the application that the caller saw.</param>
    public Task ActivateAsync(int applicationId, byte[] version, int planId, PaymentDetails payment)
    {
        return RunAsync(() => _applicationManager.ReviewAsync(applicationId, version, async (doctor, application) =>
        {
            await _appLock.AcquireAsync(AppLockNames.Doctor(doctor.Id));
            await CheckNoRequestAsync(doctor.Id);
            var plan = await _plans.FirstOrDefaultAsync(planId) ?? throw new UserFriendlyException(L("PlanNotAvailable"));
            CheckOnSale(plan);
            await OpenAsync(doctor, application, plan, payment);
        }));
    }

    /// <summary><see cref="ActivateAsync"/> for a caller that has both locks and a transaction.</summary>
    internal async Task<PlatformPayment> OpenAsync(
        Doctor doctor, DoctorApplication application, SubscriptionPlan plan, PaymentDetails details)
    {
        CheckActive(doctor);
        await _statusManager.ChangeAsync(application, ApplicationStatus.Provisioning);
        var payment = await _paymentManager.RecordAsync(doctor.Id, plan, details);

        // Before the user changes, as it asks
        await _refreshTokenManager.RevokeAllForUserAsync(doctor.UserId, RefreshTokenRevokeReason.SecurityStampChanged);
        var user = await _users.GetAsync(doctor.UserId);

        var tenant = new Tenant("d" + doctor.Id, doctor.FullName)
        {
            EditionId = plan.Id,
            DoctorApplicationId = application.Id
        };
        await _tenantManager.CreateAsync(tenant);
        await UnitOfWorkManager.Current.SaveChangesAsync();

        doctor.TenantId = tenant.Id;
        application.TenantId = tenant.Id;
        application.EditionId = plan.Id;
        foreach (var setting in await _userSettings.GetAllListAsync(s => s.UserId == user.Id && s.TenantId == null))
        {
            setting.TenantId = tenant.Id;
        }

        user.TenantId = tenant.Id;
        user.UserType = UserType.Doctor;
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        await UnitOfWorkManager.Current.SaveChangesAsync();

        await SetUpClinicAsync(tenant.Id, doctor.Id, user);

        await _subscriptions.InsertAsync(new Subscription { TenantId = tenant.Id, PlanId = plan.Id });
        await _statusManager.ChangeAsync(application, ApplicationStatus.Completed);
        await TellAsync(doctor, DoctorMessage.ClinicReady);
        await _outbox.EnqueueAsync(
            StaffNotice.Type, new StaffNotice.Payload(Notices.FinalReviewWaiting, DoctorId: doctor.Id));

        return payment;
    }

    /// <summary>For a doctor's first plan. One that was paid for while it was on sale is still given.</summary>
    internal void CheckOnSale(SubscriptionPlan plan)
    {
        if (!plan.IsActive)
        {
            throw new UserFriendlyException(L("PlanNotAvailable"));
        }
    }

    /// <summary>
    /// The final approval: the doctor's title is shown, the paid time starts today, and bookings open.
    /// </summary>
    /// <param name="version">Of the application that the caller saw.</param>
    /// <param name="title">What the documents prove. Null for none.</param>
    public Task ApproveAsync(int applicationId, byte[] version, DoctorTitle? title)
    {
        return RunAsync(() => _applicationManager.ReviewAsync(applicationId, version, async (doctor, application) =>
        {
            await _appLock.AcquireAsync(AppLockNames.Doctor(doctor.Id));
            CheckActive(doctor);
            if (application.Status != ApplicationStatus.Completed || doctor.FinalApprovedAt != null)
            {
                throw new UserFriendlyException(L("DoctorApplicationStatusChangeNotAllowed"));
            }

            if (!await _applicationManager.HasValidDocumentsAsync(doctor.Id))
            {
                throw new UserFriendlyException(L("DoctorDocumentsNotValid"));
            }

            _statusManager.Approve(doctor, title);

            var subscription = await _subscriptions.SingleAsync(s => s.TenantId == doctor.TenantId);
            var payment = await _payments.SingleAsync(p => p.DoctorId == doctor.Id);
            await ExtendAsync(subscription, payment);
            await TellAsync(doctor, DoctorMessage.DoctorApproved, subscription.PeriodEnd);
        }));
    }

    /// <summary>
    /// The final review says no, after the doctor has paid: the clinic is closed for good, and Nabda owes the whole
    /// payment. The doctor can still sign in, and reads the reason.
    /// </summary>
    /// <param name="version">Of the application that the caller saw.</param>
    public Task RejectAsync(int applicationId, byte[] version, string reason)
    {
        return RunAsync(() => _applicationManager.ReviewAsync(applicationId, version, async (doctor, application) =>
        {
            await _appLock.AcquireAsync(AppLockNames.Doctor(doctor.Id));
            if (application.Status != ApplicationStatus.Completed)
            {
                throw new UserFriendlyException(L("DoctorApplicationStatusChangeNotAllowed"));
            }

            _statusManager.RejectFinally(doctor, reason);
            await _reviewManager.RejectWaitingAsync(doctor.Id, reason);
            (await _subscriptions.SingleAsync(s => s.TenantId == doctor.TenantId)).State = SubscriptionState.Cancelled;
            await TellAsync(doctor, DoctorMessage.FinallyRejected);
        }));
    }

    /// <summary>Records that a rejected doctor got a payment back. Once for each payment, and they have made only one.</summary>
    public Task RefundAsync(int doctorId, RefundDetails details)
    {
        return RunAsync(() => _applicationManager.ChangeForReviewAsync(doctorId, async (doctor, _) =>
        {
            await _appLock.AcquireAsync(AppLockNames.Doctor(doctor.Id));
            var payment = doctor.VerificationStatus != VerificationStatus.Rejected ? null
                : await _payments.GetAll()
                    .Where(p => p.DoctorId == doctor.Id && p.Amount > 0 &&
                                !_refunds.GetAll().Any(r => r.PlatformPaymentId == p.Id))
                    .OrderBy(p => p.Id)
                    .FirstOrDefaultAsync();
            if (payment == null)
            {
                throw new UserFriendlyException(L("NothingToRefund"));
            }

            await _paymentManager.RecordRefundAsync(payment, details);
            await TellAsync(doctor, DoctorMessage.PaymentReturned);
            return true;
        }));
    }

    /// <summary>
    /// Records another payment and extends the time: after the last day if there is time left, otherwise from today.
    /// </summary>
    /// <param name="version">Of the subscription that the caller saw, so that one payment is not recorded twice.</param>
    /// <param name="planId">Null to keep the plan. For a change see <see cref="CheckRenewalAsync"/>.</param>
    public Task RenewAsync(int subscriptionId, byte[] version, int? planId, PaymentDetails payment)
    {
        return RunAsync(async () =>
        {
            var doctorId = await FindDoctorAsync(subscriptionId)
                ?? throw new EntityNotFoundException(typeof(Subscription), subscriptionId);

            await _applicationManager.ChangeForReviewAsync(doctorId, async (doctor, _) =>
            {
                await _appLock.AcquireAsync(AppLockNames.Doctor(doctor.Id));
                var subscription = await _subscriptions.GetAsync(subscriptionId);
                _applicationManager.CheckVersion(subscription.RowVersion, version);
                await CheckNoRequestAsync(doctor.Id);

                var plan = await _plans.FirstOrDefaultAsync(planId ?? subscription.PlanId)
                    ?? throw new UserFriendlyException(L("PlanNotAvailable"));
                await CheckRenewalAsync(subscription, plan);
                await ExtendAsync(doctor, subscription, plan, payment);
                return true;
            });
        });
    }

    /// <summary>
    /// Whether the time can be extended with this plan. A higher one starts at once. One that costs or allows less would
    /// take away what was paid for, so it waits until the last days.
    /// </summary>
    internal async Task CheckRenewalAsync(Subscription subscription, SubscriptionPlan plan)
    {
        if (subscription.State != SubscriptionState.Active)
        {
            throw new UserFriendlyException(L("SubscriptionNotStarted"));
        }

        if (plan.Id == subscription.PlanId)
        {
            return;
        }

        CheckOnSale(plan);
        var current = await _plans.GetAsync(subscription.PlanId);
        var daysLeft = subscription.PeriodEnd.Value.DayNumber - EgyptTime.Today(Clock.Now).DayNumber;
        if (daysLeft > DaysToLowerPlan && await IsLowerAsync(plan, current))
        {
            throw new UserFriendlyException(L("PlanChangeTooEarly", DaysToLowerPlan));
        }
    }

    private async Task<bool> IsLowerAsync(SubscriptionPlan plan, SubscriptionPlan current)
    {
        return plan.MonthlyPrice < current.MonthlyPrice ||
            await AllowsLessAsync(NabdaFeatures.MaxBranches) || await AllowsLessAsync(NabdaFeatures.MaxReceptionists);

        async Task<bool> AllowsLessAsync(string feature) =>
            await _planLimits.GetAsync(plan.Id, feature) < await _planLimits.GetAsync(current.Id, feature);
    }

    /// <summary>
    /// The months already paid for that a more expensive plan has to be topped up for, a started one as a whole. Without
    /// it, a year of the cheapest plan would become a year of the best one. The last days are free.
    /// </summary>
    public static int GetMonthsToTopUp(Subscription subscription, DateOnly today)
    {
        var daysLeft = subscription.PeriodEnd == null ? 0 : subscription.PeriodEnd.Value.DayNumber - today.DayNumber;

        return daysLeft <= DaysToLowerPlan ? 0 : (daysLeft + 30) / 31;
    }

    /// <summary>What moving to the plan costs besides its own months.</summary>
    public static decimal GetTopUp(
        Subscription subscription, SubscriptionPlan current, SubscriptionPlan plan, DateOnly today)
    {
        return Math.Max(0, plan.MonthlyPrice - current.MonthlyPrice) * GetMonthsToTopUp(subscription, today);
    }

    /// <summary><see cref="RenewAsync"/> for a caller that has both locks and a transaction, and made the checks.</summary>
    internal async Task<PlatformPayment> ExtendAsync(
        Doctor doctor, Subscription subscription, SubscriptionPlan plan, PaymentDetails details)
    {
        var topUp = GetTopUp(
            subscription, await _plans.GetAsync(subscription.PlanId), plan, EgyptTime.Today(Clock.Now));
        var payment = await _paymentManager.RecordAsync(doctor.Id, plan, details, topUp);
        if (subscription.PlanId != plan.Id)
        {
            await ChangePlanAsync(subscription, plan);
        }

        await ExtendAsync(subscription, payment);
        await TellAsync(doctor, DoctorMessage.SubscriptionRenewed, subscription.PeriodEnd);

        return payment;
    }

    private async Task ChangePlanAsync(Subscription subscription, SubscriptionPlan plan)
    {
        subscription.PlanId = plan.Id;
        (await _tenantManager.GetByIdAsync(subscription.TenantId)).EditionId = plan.Id;
        using (UnitOfWorkManager.Current.SetTenantId(subscription.TenantId))
        {
            // Not from the clinic's features, which are cached with the old plan until this transaction ends
            await ApplyBranchLimitAsync(await _planLimits.GetAsync(plan.Id, NabdaFeatures.MaxBranches));
            await _staffManager.ApplyLimitAsync(await _planLimits.GetAsync(plan.Id, NabdaFeatures.MaxReceptionists));
            await UnitOfWorkManager.Current.SaveChangesAsync();
        }
    }

    // Otherwise the same transfer could count twice: once by hand and once with the receipt
    private async Task CheckNoRequestAsync(int doctorId)
    {
        if (await _requests.GetAll().AnyAsync(r => r.DoctorId == doctorId && r.Status == PaymentRequestStatus.Pending))
        {
            throw new UserFriendlyException(L("PaymentRequestToReview"));
        }
    }

    /// <summary>Stops new bookings and changes at once. The clinic can still sign in and read its data.</summary>
    public Task SuspendAsync(int doctorId, string reason)
    {
        return ChangeDoctorAsync(
            doctorId, doctor => _statusManager.ChangeAccount(doctor, AccountStatus.Suspended, reason));
    }

    public Task ReactivateAsync(int doctorId)
    {
        return ChangeDoctorAsync(doctorId, doctor => _statusManager.ChangeAccount(doctor, AccountStatus.Active));
    }

    /// <summary>Takes the page away from visitors, so online bookings stop. The clinic goes on working.</summary>
    public Task HideAsync(int doctorId, string reason)
    {
        return ChangeDoctorAsync(doctorId, doctor => _statusManager.ChangeVisibility(doctor, true, reason));
    }

    public Task ShowAsync(int doctorId)
    {
        return ChangeDoctorAsync(doctorId, doctor => _statusManager.ChangeVisibility(doctor, false));
    }

    private Task ChangeDoctorAsync(int doctorId, Action<Doctor> change)
    {
        return RunAsync(() => _applicationManager.ChangeForReviewAsync(doctorId, async (doctor, _) =>
        {
            // Exclusive, so that no booking is half way
            await _appLock.AcquireAsync(AppLockNames.Doctor(doctor.Id));
            change(doctor);
            return true;
        }));
    }

    private async Task SetUpClinicAsync(int tenantId, int doctorId, User user)
    {
        using (UnitOfWorkManager.Current.SetTenantId(tenantId))
        {
            (await _roleManager.CreateStaticRoles(tenantId)).CheckErrors(LocalizationManager);
            await UnitOfWorkManager.Current.SaveChangesAsync();
            await _userManager.InitializeOptionsAsync(tenantId);
            (await _userManager.AddToRoleAsync(user, StaticRoleNames.Tenants.Doctor)).CheckErrors(LocalizationManager);

            await _ownedRowsMover.MoveToCurrentTenantAsync(doctorId);
            await ApplyBranchLimitAsync(await _branchLimit.GetMaxActiveAsync(tenantId));
            await _doctorSettings.InsertAsync(new DoctorSettings { TenantId = tenantId });
            await UnitOfWorkManager.Current.SaveChangesAsync();
        }
    }

    /// <summary>
    /// The oldest published branches stay. The others stop but keep their appointments, and come back with a higher plan.
    /// </summary>
    private async Task ApplyBranchLimitAsync(int max)
    {
        var branches = await _branches.GetAllListAsync(b => b.IsActive || b.InactiveReason == BranchInactiveReason.PlanLimit);
        var place = 0;
        foreach (var branch in branches
            .OrderByDescending(b => b.IsActive).ThenByDescending(b => b.IsPublished).ThenBy(b => b.Id))
        {
            branch.IsActive = place++ < max;
            branch.InactiveReason = branch.IsActive ? null : BranchInactiveReason.PlanLimit;
        }
    }

    private async Task ExtendAsync(Subscription subscription, PlatformPayment payment)
    {
        var today = EgyptTime.Today(Clock.Now);
        DateOnly start;
        if (subscription.PeriodEnd >= today)
        {
            start = subscription.PeriodEnd.Value.AddDays(1);
        }
        else
        {
            start = today;
            subscription.PeriodStart = today;
            subscription.AnchorDay = today.Day;
        }

        subscription.State = SubscriptionState.Active;
        subscription.PeriodEnd = SubscriptionDates.GetEnd(start, payment.Months, subscription.AnchorDay.Value);

        await _periods.InsertAsync(new SubscriptionPeriod
        {
            SubscriptionId = subscription.Id,
            PaymentId = payment.Id,
            PlanId = payment.PlanId,
            StartDate = start,
            EndDate = subscription.PeriodEnd.Value
        });
    }

    private void CheckActive(Doctor doctor)
    {
        if (doctor.AccountStatus != AccountStatus.Active)
        {
            throw new UserFriendlyException(L("DoctorAccountNotActive"));
        }
    }

    private async Task<int?> FindDoctorAsync(int subscriptionId)
    {
        using var unitOfWork = UnitOfWorkManager.Begin(TransactionScopeOption.RequiresNew);
        var doctorId = await (
            from s in _subscriptions.GetAll()
            join d in _doctors.GetAll() on s.TenantId equals d.TenantId
            where s.Id == subscriptionId
            select (int?)d.Id).FirstOrDefaultAsync();
        await unitOfWork.CompleteAsync();

        return doctorId;
    }

    private Task RunAsync(Func<Task> work)
    {
        return PlatformPaymentManager.ExplainAsync(L, work);
    }

    private Task TellAsync(Doctor doctor, DoctorMessage message, DateOnly? date = null)
    {
        return _outbox.EnqueueAsync(DoctorNotification.Type, new DoctorNotification.Payload(doctor.Id, message, null, date));
    }
}

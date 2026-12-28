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
using Nabda.Locking;
using Nabda.MultiTenancy;
using Nabda.Outbox;
using Nabda.Scheduling;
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
    private readonly DoctorApplicationManager _applicationManager;
    private readonly DoctorStatusManager _statusManager;
    private readonly PlatformPaymentManager _paymentManager;
    private readonly RefreshTokenManager _refreshTokenManager;
    private readonly TenantManager _tenantManager;
    private readonly RoleManager _roleManager;
    private readonly UserManager _userManager;
    private readonly IOwnedRowsMover _ownedRowsMover;
    private readonly IBranchLimit _branchLimit;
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

    public ClinicActivationManager(
        DoctorApplicationManager applicationManager,
        DoctorStatusManager statusManager,
        PlatformPaymentManager paymentManager,
        RefreshTokenManager refreshTokenManager,
        TenantManager tenantManager,
        RoleManager roleManager,
        UserManager userManager,
        IOwnedRowsMover ownedRowsMover,
        IBranchLimit branchLimit,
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
        IRepository<PlatformPayment, long> payments)
    {
        _applicationManager = applicationManager;
        _statusManager = statusManager;
        _paymentManager = paymentManager;
        _refreshTokenManager = refreshTokenManager;
        _tenantManager = tenantManager;
        _roleManager = roleManager;
        _userManager = userManager;
        _ownedRowsMover = ownedRowsMover;
        _branchLimit = branchLimit;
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
            CheckActive(doctor);
            var plan = await _plans.FirstOrDefaultAsync(p => p.Id == planId && p.IsActive)
                ?? throw new UserFriendlyException(L("PlanNotAvailable"));

            await _statusManager.ChangeAsync(application, ApplicationStatus.Provisioning);
            await _paymentManager.RecordAsync(doctor.Id, plan, payment);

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
        }));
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
    /// Records another payment and extends the time: after the last day if there is time left, otherwise from today. The
    /// plan stays the same.
    /// </summary>
    /// <param name="version">Of the subscription that the caller saw, so that one payment is not recorded twice.</param>
    public Task RenewAsync(int subscriptionId, byte[] version, PaymentDetails payment)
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
                if (subscription.State != SubscriptionState.Active)
                {
                    throw new UserFriendlyException(L("SubscriptionNotStarted"));
                }

                var plan = await _plans.GetAsync(subscription.PlanId);
                await ExtendAsync(subscription, await _paymentManager.RecordAsync(doctor.Id, plan, payment));
                await TellAsync(doctor, DoctorMessage.SubscriptionRenewed, subscription.PeriodEnd);
                return true;
            });
        });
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
            await ApplyBranchLimitAsync(tenantId);
            await _doctorSettings.InsertAsync(new DoctorSettings { TenantId = tenantId });
            await UnitOfWorkManager.Current.SaveChangesAsync();
        }
    }

    /// <summary>Before paying, a doctor could have as many branches as the highest plan. The oldest published ones stay.</summary>
    private async Task ApplyBranchLimitAsync(int tenantId)
    {
        var max = await _branchLimit.GetMaxActiveAsync(tenantId);
        var active = await _branches.GetAllListAsync(b => b.IsActive);
        foreach (var branch in active.OrderByDescending(b => b.IsPublished).ThenBy(b => b.Id).Skip(max))
        {
            branch.IsActive = false;
            branch.InactiveReason = BranchInactiveReason.PlanLimit;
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

    private async Task RunAsync(Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (DbUpdateException exception) when (PlatformPaymentManager.IsReferenceUsed(exception))
        {
            throw new UserFriendlyException(L("PaymentReferenceUsed"));
        }
    }

    private Task TellAsync(Doctor doctor, DoctorMessage message, DateOnly? date = null)
    {
        return _outbox.EnqueueAsync(DoctorNotification.Type, new DoctorNotification.Payload(doctor.Id, message, null, date));
    }
}

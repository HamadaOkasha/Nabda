using Abp.Application.Features;
using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Runtime.Session;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Bookings;
using Nabda.Branches;
using Nabda.Features;
using Nabda.Locking;
using Nabda.Medical;
using Nabda.Scheduling;
using Nabda.Services;
using Nabda.Timing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.FollowUps;

public record FollowUpPolicyDetails(
    bool IsEnabled,
    int MaxCount,
    int ValidityDays,
    decimal Price,
    int DurationMinutes,
    PaymentPolicy PaymentPolicy,
    decimal? DepositAmount,
    bool NeedsApproval,
    bool OnlineBookingEnabled,
    IReadOnlyCollection<int> BranchIds);

/// <summary>
/// The rules of follow-ups: what the doctor allows, what each visit gave, and how much of it is left. The booking itself
/// is in <see cref="BookingManager"/>.
/// </summary>
public class FollowUpManager : DomainService
{
    private static readonly AppointmentStatus[] CancelledStatuses =
    {
        AppointmentStatus.CancelledByDoctor, AppointmentStatus.CancelledByPatient
    };

    private readonly IAppLock _appLock;
    private readonly IFeatureChecker _features;
    private readonly IRepository<FollowUpPolicy> _policies;
    private readonly IRepository<FollowUpPolicyBranch> _policyBranches;
    private readonly IRepository<FollowUpEntitlement, long> _entitlements;
    private readonly IRepository<Appointment, long> _appointments;
    private readonly IRepository<Branch> _branches;
    private readonly IRepository<Service> _services;
    private readonly IRepository<MedicalVisit, long> _visits;
    private readonly BookingEligibility _eligibility;

    public IAbpSession AbpSession { get; set; } = NullAbpSession.Instance;

    public FollowUpManager(
        IAppLock appLock,
        IFeatureChecker features,
        IRepository<FollowUpPolicy> policies,
        IRepository<FollowUpPolicyBranch> policyBranches,
        IRepository<FollowUpEntitlement, long> entitlements,
        IRepository<Appointment, long> appointments,
        IRepository<Branch> branches,
        IRepository<Service> services,
        IRepository<MedicalVisit, long> visits,
        BookingEligibility eligibility)
    {
        _appLock = appLock;
        _features = features;
        _policies = policies;
        _policyBranches = policyBranches;
        _entitlements = entitlements;
        _appointments = appointments;
        _branches = branches;
        _services = services;
        _visits = visits;
        _eligibility = eligibility;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <returns>Null if the doctor has never saved one for the service.</returns>
    public async Task<(FollowUpPolicy Policy, List<int> BranchIds)?> FindPolicyAsync(int serviceId)
    {
        var policy = await _policies.FirstOrDefaultAsync(p => p.Id == serviceId);

        return policy == null ? null : (policy, await GetPolicyBranchIdsAsync(serviceId));
    }

    /// <summary>For visits that are completed from now on. Call it only after the check for a change of the setup.</summary>
    public async Task SetPolicyAsync(Service service, FollowUpPolicyDetails details)
    {
        if (details.IsEnabled && AbpSession.TenantId != null && !await _features.IsEnabledAsync(NabdaFeatures.FollowUps))
        {
            throw new UserFriendlyException(L("PlanWithoutFollowUps"));
        }

        if (details.MaxCount is < 1 or > FollowUpPolicy.MaxFollowUps ||
            details.ValidityDays is < 1 or > FollowUpPolicy.MaxValidityDays)
        {
            throw new UserFriendlyException(
                L("FollowUpPolicyInvalid", FollowUpPolicy.MaxFollowUps, FollowUpPolicy.MaxValidityDays));
        }

        ServiceManager.CheckTerms(
            LocalizationSource, details.Price, details.DurationMinutes, details.PaymentPolicy, details.DepositAmount);

        var wanted = details.BranchIds.Distinct().ToList();
        var found = await _branches.GetAll()
            .Where(b => b.OwnerDoctorId == service.OwnerDoctorId && wanted.Contains(b.Id)).Select(b => b.Id).ToListAsync();
        if (found.Count != wanted.Count)
        {
            throw new EntityNotFoundException(typeof(Branch), wanted.Except(found).First());
        }

        var policy = await _policies.FirstOrDefaultAsync(p => p.Id == service.Id);
        var isNew = policy == null;
        policy ??= new FollowUpPolicy
        {
            Id = service.Id, TenantId = service.TenantId, OwnerDoctorId = service.OwnerDoctorId
        };
        policy.IsEnabled = details.IsEnabled;
        policy.MaxCount = details.MaxCount;
        policy.ValidityDays = details.ValidityDays;
        policy.Price = details.Price;
        policy.DurationMinutes = details.DurationMinutes;
        policy.PaymentPolicy = details.PaymentPolicy;
        policy.DepositAmount = details.DepositAmount;
        policy.NeedsApproval = details.NeedsApproval;
        policy.OnlineBookingEnabled = details.OnlineBookingEnabled;
        if (isNew)
        {
            await _policies.InsertAsync(policy);
            await CurrentUnitOfWork.SaveChangesAsync();
        }

        var links = await _policyBranches.GetAllListAsync(b => b.ServiceId == service.Id);
        foreach (var link in links.Where(l => !wanted.Contains(l.BranchId)))
        {
            await _policyBranches.DeleteAsync(link);
        }

        foreach (var branchId in wanted.Except(links.Select(l => l.BranchId)))
        {
            await _policyBranches.InsertAsync(new FollowUpPolicyBranch
            {
                TenantId = service.TenantId, OwnerDoctorId = service.OwnerDoctorId, ServiceId = service.Id, BranchId = branchId
            });
        }
    }

    /// <summary>The visit is over. Doing it again, or for a follow-up, gives nothing more.</summary>
    internal async Task GrantAsync(Appointment appointment, DateTime now)
    {
        if (appointment.Type != AppointmentType.Regular || !await _features.IsEnabledAsync(NabdaFeatures.FollowUps))
        {
            return;
        }

        var policy = await _policies.FirstOrDefaultAsync(p => p.Id == appointment.ServiceId && p.IsEnabled);
        if (policy == null || await _entitlements.CountAsync(e => e.OriginalAppointmentId == appointment.Id) > 0)
        {
            return;
        }

        var today = EgyptTime.Today(now);
        await _entitlements.InsertAsync(new FollowUpEntitlement
        {
            TenantId = appointment.TenantId,
            OriginalAppointmentId = appointment.Id,
            ServiceId = appointment.ServiceId,
            CompletedOn = today,
            ValidUntil = today.AddDays(policy.ValidityDays),
            MaxCount = policy.MaxCount,
            Price = policy.Price,
            DurationMinutes = policy.DurationMinutes,
            BufferMinutes = appointment.BufferMinutes,
            PaymentPolicy = policy.PaymentPolicy,
            DepositAmount = policy.DepositAmount
        });
    }

    /// <summary>The last day on which a follow-up of this visit can be, for the advice of the doctor.</summary>
    /// <returns>Null if there is none to book after it, so that nothing limits the advice.</returns>
    public async Task<DateOnly?> FindLastDayAsync(Appointment appointment)
    {
        if (appointment.OriginalAppointmentId != null)
        {
            var status = await FindAsync(appointment.OriginalAppointmentId.Value);

            return status?.CanBook(appointment.LocalDate.AddDays(1)) == true ? status.Terms.ValidUntil : null;
        }

        var granted = await (await _entitlements.GetAllAsync())
            .Where(e => e.OriginalAppointmentId == appointment.Id).Select(e => (DateOnly?)e.ValidUntil)
            .FirstOrDefaultAsync();
        if (granted != null || appointment.Status == AppointmentStatus.Completed || !await _features.IsEnabledAsync(NabdaFeatures.FollowUps))
        {
            return granted;
        }

        // The visit is not over yet, so it will give what the doctor allows today
        var policy = await _policies.FirstOrDefaultAsync(p => p.Id == appointment.ServiceId && p.IsEnabled);

        return policy == null ? null : EgyptTime.Today(Clock.Now).AddDays(policy.ValidityDays);
    }

    /// <returns>Null if the visit gave none.</returns>
    public async Task<FollowUpStatus> FindAsync(long originalAppointmentId)
    {
        var terms = await FindTermsAsync(originalAppointmentId);

        return terms == null
            ? null
            : new FollowUpStatus(terms, await _appointments.CountAsync(a =>
                a.OriginalAppointmentId == originalAppointmentId && !CancelledStatuses.Contains(a.Status)));
    }

    /// <summary>Where the patient can book a follow-up of this visit on the site now.</summary>
    /// <returns>Empty if they cannot.</returns>
    public async Task<List<Branch>> FindOnlineBranchesAsync(Appointment original, FollowUpStatus status)
    {
        var now = Clock.Now;
        if (status?.CanBook(EgyptTime.Today(now)) != true || !status.Terms.OnlineBookingEnabled ||
            await _eligibility.GetReasonAsync(original.DoctorId, SlotChannel.Online, now) != null)
        {
            return new List<Branch>();
        }

        return await (await _branches.GetAllAsync()).AsNoTracking()
            .Where(b => status.Terms.BranchIds.Contains(b.Id) && b.IsActive && b.IsPublished).OrderBy(b => b.Id).ToListAsync();
    }

    /// <summary>
    /// Whether to remind the patient: they have booked none, can still do it on the site, and today is not the last day.
    /// </summary>
    public async Task<bool> CanRemindAsync(Appointment original)
    {
        var status = await FindAsync(original.Id);

        return status is { Used: 0 } && EgyptTime.Today(Clock.Now) < status.Terms.ValidUntil &&
               (await FindOnlineBranchesAsync(original, status)).Count > 0;
    }

    /// <returns>Null if the visit gave none, or its service was deleted since.</returns>
    public async Task<FollowUpTerms> FindTermsAsync(long originalAppointmentId)
    {
        var entitlement = await (await _entitlements.GetAllAsync()).AsNoTracking()
            .FirstOrDefaultAsync(e => e.OriginalAppointmentId == originalAppointmentId);
        if (entitlement == null || await _services.CountAsync(s => s.Id == entitlement.ServiceId) == 0)
        {
            return null;
        }

        var policy = await FindPolicyAsync(entitlement.ServiceId);
        var branchIds = policy?.BranchIds;
        if (branchIds is not { Count: > 0 })
        {
            // The filter leaves only the branches of this clinic, which is one doctor
            branchIds = await (await _branches.GetAllAsync()).Select(b => b.Id).ToListAsync();
        }

        var recommended = await (await _visits.GetAllAsync())
            .Where(v => v.AppointmentId == originalAppointmentId).Select(v => v.RecommendedFollowUpDate)
            .FirstOrDefaultAsync();

        return new FollowUpTerms(
            entitlement,
            policy?.Policy.NeedsApproval ?? true,
            policy?.Policy.OnlineBookingEnabled ?? false,
            branchIds,
            recommended);
    }

    /// <summary>
    /// One more follow-up of this visit can be booked, and nobody else can take it before the transaction ends.
    /// </summary>
    internal async Task RequireOneLeftAsync(BookingContext context, long originalAppointmentId, SlotChannel channel)
    {
        await _appLock.AcquireAsync(AppLockNames.FollowUp(originalAppointmentId), BookingTransaction.LockTimeout);
        var status = await FindAsync(originalAppointmentId);
        if (status == null || EgyptTime.Today(context.Now) > status.Terms.ValidUntil ||
            channel == SlotChannel.Online && !status.Terms.OnlineBookingEnabled)
        {
            throw new BookingRefusedException(BookingRefusal.NotAvailable, L("FollowUpNotAvailable"));
        }

        if (status.Remaining == 0)
        {
            throw new BookingRefusedException(BookingRefusal.NotAvailable, L("FollowUpsUsed"));
        }
    }

    private Task<List<int>> GetPolicyBranchIdsAsync(int serviceId)
    {
        return _policyBranches.GetAll().Where(b => b.ServiceId == serviceId).Select(b => b.BranchId).ToListAsync();
    }
}

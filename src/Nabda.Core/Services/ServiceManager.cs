using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Localization;
using Abp.Localization.Sources;
using Abp.Runtime.Session;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Bookings;
using Nabda.Branches;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Services;

/// <summary>What the doctor writes about a service.</summary>
public record ServiceDetails(
    string NameAr,
    string NameEn,
    string Description,
    ServiceType Type,
    decimal Price,
    int DurationMinutes,
    int BufferMinutes,
    PaymentPolicy PaymentPolicy,
    decimal? DepositAmount,
    bool NeedsApproval,
    bool BookingEnabled,
    ProcedureDetails Requirements = null);

/// <summary>
/// The rules of the services. Call the methods that change one only after
/// <see cref="Doctors.DoctorAccess.CheckForChangeAsync"/>.
/// </summary>
public class ServiceManager : DomainService
{
    private readonly IRepository<Service> _services;
    private readonly IRepository<ServiceBranch> _serviceBranches;
    private readonly IRepository<Branch> _branches;
    private readonly IAffectedAppointments _affectedAppointments;
    private readonly ProcedureRules _procedures;

    public IAbpSession AbpSession { get; set; } = NullAbpSession.Instance;

    public ServiceManager(
        IRepository<Service> services,
        IRepository<ServiceBranch> serviceBranches,
        IRepository<Branch> branches,
        IAffectedAppointments affectedAppointments,
        ProcedureRules procedures)
    {
        _services = services;
        _serviceBranches = serviceBranches;
        _branches = branches;
        _affectedAppointments = affectedAppointments;
        _procedures = procedures;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    public async Task<Service> CreateAsync(int doctorId, ServiceDetails details)
    {
        var service = new Service { OwnerDoctorId = doctorId, TenantId = AbpSession.TenantId };
        Set(service, details);
        await _services.InsertAndGetIdAsync(service);
        await _procedures.SetAsync(service, details.Requirements);

        return service;
    }

    /// <summary>A new price, duration or requirement is for new bookings only.</summary>
    public async Task UpdateAsync(Service service, ServiceDetails details)
    {
        Set(service, details);
        await _procedures.SetAsync(service, details.Requirements);
    }

    /// <summary>Also for the terms of follow-ups.</summary>
    internal static void CheckTerms(
        ILocalizationSource texts, decimal price, int durationMinutes, PaymentPolicy payment, decimal? deposit)
    {
        if (price < 0 || price > Service.MaxPrice || decimal.Round(price, 2) != price)
        {
            throw new UserFriendlyException(texts.GetString("ServicePriceInvalid"));
        }

        var isDeposit = payment == PaymentPolicy.Deposit;
        if (isDeposit != (deposit != null) ||
            isDeposit && (deposit <= 0 || deposit > price || decimal.Round(deposit.Value, 2) != deposit) ||
            payment == PaymentPolicy.Full && price == 0)
        {
            throw new UserFriendlyException(texts.GetString("ServiceDepositInvalid"));
        }

        if (durationMinutes < Service.MinDurationMinutes || durationMinutes > Service.MaxDurationMinutes)
        {
            throw new UserFriendlyException(
                texts.GetString("ServiceDurationInvalid", Service.MinDurationMinutes, Service.MaxDurationMinutes));
        }
    }

    private void Set(Service service, ServiceDetails details)
    {
        CheckTerms(
            LocalizationSource, details.Price, details.DurationMinutes, details.PaymentPolicy, details.DepositAmount);
        if (details.BufferMinutes < 0 || details.BufferMinutes > Service.MaxBufferMinutes)
        {
            throw new UserFriendlyException(L("ServiceBufferInvalid", Service.MaxBufferMinutes));
        }

        service.NameAr = details.NameAr.Trim();
        service.NameEn = details.NameEn?.Trim();
        service.Description = details.Description?.Trim();
        service.Type = details.Type;
        service.Price = details.Price;
        service.DurationMinutes = details.DurationMinutes;
        service.BufferMinutes = details.BufferMinutes;
        service.PaymentPolicy = details.PaymentPolicy;
        service.DepositAmount = details.DepositAmount;
        service.NeedsApproval = details.NeedsApproval;
        service.BookingEnabled = details.BookingEnabled;
    }

    public async Task<ChangeResult> DeactivateAsync(Service service, int confirmedCount)
    {
        var result = ChangeResult.For(
            await _affectedAppointments.GetFutureAsync(null, service.Id), confirmedCount);
        if (result.Saved)
        {
            service.IsActive = false;
        }

        return result;
    }

    /// <summary>Makes these the branches that offer the service.</summary>
    /// <exception cref="EntityNotFoundException">One of them is not a branch of the service's doctor.</exception>
    public async Task<ChangeResult> SetBranchesAsync(
        Service service, IReadOnlyCollection<int> branchIds, int confirmedCount)
    {
        var wanted = branchIds.Distinct().ToList();
        var found = await _branches.GetAll()
            .Where(b => b.OwnerDoctorId == service.OwnerDoctorId && wanted.Contains(b.Id))
            .Select(b => b.Id)
            .ToListAsync();
        if (found.Count != wanted.Count)
        {
            throw new EntityNotFoundException(typeof(Branch), wanted.Except(found).First());
        }

        var links = await _serviceBranches.GetAllListAsync(l => l.ServiceId == service.Id);
        var removed = links.Where(l => !wanted.Contains(l.BranchId)).ToList();

        var affected = new List<long>();
        foreach (var link in removed)
        {
            affected.AddRange(await _affectedAppointments.GetFutureAsync(link.BranchId, service.Id));
        }

        var result = ChangeResult.For(affected, confirmedCount);
        if (!result.Saved)
        {
            return result;
        }

        foreach (var link in removed)
        {
            await _serviceBranches.DeleteAsync(link);
        }

        foreach (var branchId in wanted.Except(links.Select(l => l.BranchId)))
        {
            await _serviceBranches.InsertAsync(new ServiceBranch
            {
                TenantId = service.TenantId, OwnerDoctorId = service.OwnerDoctorId, ServiceId = service.Id,
                BranchId = branchId
            });
        }

        return result;
    }

    public async Task DeleteAsync(Service service)
    {
        if ((await _affectedAppointments.GetFutureAsync(null, service.Id)).Count > 0)
        {
            throw new UserFriendlyException(L("ServiceHasAppointments"));
        }

        // The sessions keep their rows for it: without any, a session would offer every service.
        await _serviceBranches.DeleteAsync(l => l.ServiceId == service.Id);
        await _services.DeleteAsync(service);
    }
}

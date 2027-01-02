using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Runtime.Session;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Doctors;
using Nabda.Payments.Dto;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Payments;

/// <summary>Where patients of the caller's clinic send money. Without one, they pay at the clinic.</summary>
[AbpAuthorize(PermissionNames.Clinic_Settings)]
public class PaymentAccountAppService : NabdaAppServiceBase, IPaymentAccountAppService
{
    private readonly IRepository<ClinicPaymentAccount> _accounts;
    private readonly PaymentAccountUsage _usage;
    private readonly DoctorAccess _doctorAccess;

    public PaymentAccountAppService(
        IRepository<ClinicPaymentAccount> accounts, PaymentAccountUsage usage, DoctorAccess doctorAccess)
    {
        _usage = usage;
        _accounts = accounts;
        _doctorAccess = doctorAccess;
    }

    public async Task<ListResultDto<PaymentAccountUsageDto>> GetAllAsync()
    {
        await _doctorAccess.CheckAsync(PermissionNames.Clinic_Settings);
        var accounts = await _accounts.GetAll().AsNoTracking()
            .OrderBy(a => a.Id).Take(ClinicPaymentAccount.MaxCount).ToListAsync();

        var used = await _usage.GetUsedAsync(accounts.Select(a => a.Id).ToList());

        return new ListResultDto<PaymentAccountUsageDto>(accounts.Select(a =>
        {
            var sum = used.GetValueOrDefault(a.Id);

            return Fill(new PaymentAccountUsageDto
            {
                UsedThisMonth = sum,
                IsNearLimit = PaymentAccountUsage.IsNear(a, sum),
                IsLimitReached = PaymentAccountUsage.IsReached(a, sum)
            }, a);
        }).ToList());
    }

    public async Task<PaymentAccountDto> CreateAsync(PaymentAccountInputDto input)
    {
        await _doctorAccess.CheckForChangeAsync(PermissionNames.Clinic_Settings);
        if (await _accounts.CountAsync() >= ClinicPaymentAccount.MaxCount)
        {
            throw new UserFriendlyException(L("PaymentAccountsFull", ClinicPaymentAccount.MaxCount));
        }

        var account = new ClinicPaymentAccount { TenantId = AbpSession.GetTenantId(), IsActive = input.IsActive };
        Set(account, input);
        await _accounts.InsertAndGetIdAsync(account);

        return Fill(new PaymentAccountDto(), account);
    }

    /// <summary>
    /// Does not pause it or show it again: a page that was opened before somebody paused it would undo that.
    /// </summary>
    public async Task<PaymentAccountDto> UpdateAsync(PaymentAccountDto input)
    {
        await _doctorAccess.CheckForChangeAsync(PermissionNames.Clinic_Settings);
        var account = await _accounts.GetAsync(input.Id);
        Set(account, input);

        return Fill(new PaymentAccountDto(), account);
    }

    public async Task SetActiveAsync(SetPaymentAccountActiveDto input)
    {
        await _doctorAccess.CheckForChangeAsync(PermissionNames.Clinic_Settings);
        (await _accounts.GetAsync(input.Id)).IsActive = input.IsActive;
    }

    public async Task DeleteAsync(EntityDto input)
    {
        await _doctorAccess.CheckForChangeAsync(PermissionNames.Clinic_Settings);
        await _accounts.DeleteAsync(await _accounts.GetAsync(input.Id));
    }

    private void Set(ClinicPaymentAccount account, PaymentAccountInputDto input)
    {
        if (input.Method == ClinicPaymentMethod.Cash)
        {
            throw new UserFriendlyException(L("ClinicPaymentMethodNotAllowed"));
        }

        if (input.MonthlyLimit is { } limit && decimal.Round(limit, 2) != limit)
        {
            throw new UserFriendlyException(L("ClinicPaymentAmountInvalid"));
        }

        account.Method = input.Method;
        account.AccountNumber = input.AccountNumber.Trim();
        account.AccountName = input.AccountName.Trim();
        account.MonthlyLimit = input.MonthlyLimit;
    }

    private static T Fill<T>(T dto, ClinicPaymentAccount account) where T : PaymentAccountDto
    {
        dto.Id = account.Id;
        dto.Method = account.Method;
        dto.AccountNumber = account.AccountNumber;
        dto.AccountName = account.AccountName;
        dto.IsActive = account.IsActive;
        dto.MonthlyLimit = account.MonthlyLimit;

        return dto;
    }
}

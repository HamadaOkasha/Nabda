using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Runtime.Session;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Doctors;
using Nabda.Payments.Dto;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Payments;

/// <summary>Where patients of the caller's clinic send money. Without one, they pay at the clinic.</summary>
[AbpAuthorize(PermissionNames.Clinic_Settings)]
public class PaymentAccountAppService : NabdaAppServiceBase, IPaymentAccountAppService
{
    private readonly IRepository<ClinicPaymentAccount> _accounts;
    private readonly DoctorAccess _doctorAccess;

    public PaymentAccountAppService(IRepository<ClinicPaymentAccount> accounts, DoctorAccess doctorAccess)
    {
        _accounts = accounts;
        _doctorAccess = doctorAccess;
    }

    public async Task<ListResultDto<PaymentAccountDto>> GetAllAsync()
    {
        await _doctorAccess.CheckAsync(PermissionNames.Clinic_Settings);
        var accounts = await _accounts.GetAll().AsNoTracking()
            .OrderBy(a => a.Id).Take(ClinicPaymentAccount.MaxCount).ToListAsync();

        return new ListResultDto<PaymentAccountDto>(accounts.Select(ToDto).ToList());
    }

    public async Task<PaymentAccountDto> CreateAsync(PaymentAccountInputDto input)
    {
        await _doctorAccess.CheckForChangeAsync(PermissionNames.Clinic_Settings);
        if (await _accounts.CountAsync() >= ClinicPaymentAccount.MaxCount)
        {
            throw new UserFriendlyException(L("PaymentAccountsFull", ClinicPaymentAccount.MaxCount));
        }

        var account = new ClinicPaymentAccount { TenantId = AbpSession.GetTenantId() };
        Set(account, input);
        await _accounts.InsertAndGetIdAsync(account);

        return ToDto(account);
    }

    public async Task<PaymentAccountDto> UpdateAsync(PaymentAccountDto input)
    {
        await _doctorAccess.CheckForChangeAsync(PermissionNames.Clinic_Settings);
        var account = await _accounts.GetAsync(input.Id);
        Set(account, input);

        return ToDto(account);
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

        account.Method = input.Method;
        account.AccountNumber = input.AccountNumber.Trim();
        account.AccountName = input.AccountName.Trim();
        account.IsActive = input.IsActive;
    }

    private static PaymentAccountDto ToDto(ClinicPaymentAccount account)
    {
        return new PaymentAccountDto
        {
            Id = account.Id,
            Method = account.Method,
            AccountNumber = account.AccountNumber,
            AccountName = account.AccountName,
            IsActive = account.IsActive
        };
    }
}

using Abp.Dependency;
using Abp.Domain.Repositories;
using Microsoft.EntityFrameworkCore;
using Nabda.Bookings;
using Nabda.Payments;
using Nabda.PublicPages.Dto;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.PublicPages.Guests;

/// <summary>Where the patients of the current clinic send money.</summary>
public class GuestPayments : ITransientDependency
{
    private readonly BookingTransaction _transaction;
    private readonly IRepository<ClinicPaymentAccount> _accounts;

    public GuestPayments(BookingTransaction transaction, IRepository<ClinicPaymentAccount> accounts)
    {
        _transaction = transaction;
        _accounts = accounts;
    }

    public Task<List<GuestPaymentAccountDto>> GetAccountsAsync()
    {
        return _transaction.ReadAsync(async () => await (await _accounts.GetAllAsync()).AsNoTracking()
            .Where(a => a.IsActive)
            .OrderBy(a => a.Id)
            .Take(ClinicPaymentAccount.MaxCount)
            .Select(a => new GuestPaymentAccountDto
            {
                Method = a.Method,
                AccountNumber = a.AccountNumber,
                AccountName = a.AccountName
            })
            .ToListAsync());
    }
}

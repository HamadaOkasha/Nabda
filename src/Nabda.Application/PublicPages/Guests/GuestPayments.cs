using Abp.Dependency;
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
    private readonly PaymentAccountUsage _accounts;

    public GuestPayments(BookingTransaction transaction, PaymentAccountUsage accounts)
    {
        _transaction = transaction;
        _accounts = accounts;
    }

    public Task<List<GuestPaymentAccountDto>> GetAccountsAsync()
    {
        return _transaction.ReadAsync(async () => (await _accounts.GetVisibleAsync())
            .Select(a => new GuestPaymentAccountDto
            {
                Id = a.Id,
                Method = a.Method,
                AccountNumber = a.AccountNumber,
                AccountName = a.AccountName
            })
            .ToList());
    }
}

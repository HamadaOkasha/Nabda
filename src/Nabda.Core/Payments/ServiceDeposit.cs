using Abp.Dependency;
using Abp.Domain.Repositories;
using Nabda.Services;
using System.Threading.Tasks;

namespace Nabda.Payments;

/// <summary>What a patient has to transfer before a booking of their own is accepted.</summary>
public class ServiceDeposit : ITransientDependency
{
    private readonly IRepository<ClinicPaymentAccount> _accounts;

    public ServiceDeposit(IRepository<ClinicPaymentAccount> accounts)
    {
        _accounts = accounts;
    }

    /// <returns>Zero for payment at the clinic, also while the clinic shows no account to send money to.</returns>
    public async Task<decimal> GetAsync(Service service)
    {
        var due = service.PaymentPolicy switch
        {
            PaymentPolicy.Full => service.Price,
            PaymentPolicy.Deposit => service.DepositAmount ?? 0,
            _ => 0
        };

        return due > 0 && await _accounts.CountAsync(a => a.IsActive) > 0 ? due : 0;
    }
}

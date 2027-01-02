using Abp.Dependency;
using Nabda.Services;
using System.Threading.Tasks;

namespace Nabda.Payments;

/// <summary>What a patient has to transfer before a booking of their own is accepted.</summary>
public class ServiceDeposit : ITransientDependency
{
    private readonly PaymentAccountUsage _accounts;

    public ServiceDeposit(PaymentAccountUsage accounts)
    {
        _accounts = accounts;
    }

    /// <returns>Zero for payment at the clinic, also while the clinic shows no account to send money to.</returns>
    public async Task<decimal> GetAsync(Service service)
    {
        var due = GetDue(service);

        return due > 0 && await CanTransferAsync() ? due : 0;
    }

    /// <summary>Whether patients see an account of the clinic.</summary>
    public async Task<bool> CanTransferAsync()
    {
        return (await _accounts.GetVisibleAsync()).Count > 0;
    }

    /// <summary>While <see cref="CanTransferAsync"/>.</summary>
    public static decimal GetDue(Service service)
    {
        return service.PaymentPolicy switch
        {
            PaymentPolicy.Full => service.Price,
            PaymentPolicy.Deposit => service.DepositAmount ?? 0,
            _ => 0
        };
    }
}

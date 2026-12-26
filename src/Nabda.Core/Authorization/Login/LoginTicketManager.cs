using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.Extensions;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Users;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Authorization.Login;

/// <summary>Short-lived, single-use tickets for choosing between several accounts after the password.</summary>
public class LoginTicketManager : DomainService
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);

    private readonly IRepository<LoginTicket, long> _ticketRepository;
    private readonly LoginAccountChecker _accountChecker;

    public LoginTicketManager(IRepository<LoginTicket, long> ticketRepository, LoginAccountChecker accountChecker)
    {
        _ticketRepository = ticketRepository;
        _accountChecker = accountChecker;
    }

    /// <param name="users">The accounts whose password was just verified.</param>
    /// <returns>The ticket. Only its hash is stored.</returns>
    [UnitOfWork]
    public virtual async Task<string> CreateAsync(IReadOnlyCollection<User> users, bool rememberMe, string deviceName)
    {
        var ticket = SecretToken.Create();

        await _ticketRepository.InsertAsync(new LoginTicket
        {
            TokenHash = SecretToken.Hash(ticket),
            AllowedAccounts = string.Join(";", users.Select(u => string.Create(
                CultureInfo.InvariantCulture, $"{u.Id}:{u.TenantId}:{SecretToken.Hash(u.SecurityStamp)}"))),
            ExpiresAt = Clock.Now.Add(Lifetime),
            RememberMe = rememberMe,
            DeviceName = deviceName?.Truncate(RefreshToken.MaxDeviceNameLength)
        });

        return ticket;
    }

    /// <summary>
    /// Uses the ticket up for one of its accounts. Choosing an account that is not on it leaves it usable.
    /// </summary>
    [UnitOfWork]
    public virtual async Task<LoginTicketResult> ConsumeAsync(string ticket, long userId)
    {
        var failed = new LoginTicketResult();
        var hash = SecretToken.Hash(ticket);

        var stored = await (await _ticketRepository.GetAllAsync())
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.TokenHash == hash);

        var account = stored?.AllowedAccounts
            .Split(';')
            .Select(a => a.Split(':'))
            .FirstOrDefault(a => a[0] == userId.ToString(CultureInfo.InvariantCulture));

        if (account == null)
        {
            return failed;
        }

        // One conditional update, so that of two parallel requests only one succeeds.
        var now = Clock.Now;
        var consumed = await (await _ticketRepository.GetAllAsync())
            .Where(t => t.Id == stored.Id && t.ConsumedAt == null && t.ExpiresAt > now)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.ConsumedAt, now));

        if (consumed != 1)
        {
            return failed;
        }

        var tenantId = account[1].Length == 0 ? (int?)null : int.Parse(account[1], CultureInfo.InvariantCulture);
        var (user, _) = await _accountChecker.CheckAsync(userId, tenantId, account[2]);

        return user == null
            ? failed
            : new LoginTicketResult { User = user, RememberMe = stored.RememberMe, DeviceName = stored.DeviceName };
    }
}

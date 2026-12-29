using Abp.Auditing;
using Abp.Authorization;
using Abp.Authorization.Users;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Users;
using Nabda.Locking;
using Nabda.MultiTenancy;
using Nabda.Validation;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace Nabda.Authorization.Login;

/// <summary>
/// Checks a password before anyone is signed in, so the accounts of all clinics are searched.
/// An empty result never says why: unknown, wrong password, locked, inactive or closed clinic.
/// </summary>
public class PasswordLoginManager : DomainService
{
    /// <summary>Checked when there is no account, so that such a request costs as much as any other.</summary>
    private static string _dummyHash;

    /// <summary>
    /// Short, so that a queued attempt is still answered in time. One that gives up checks no password.
    /// </summary>
    private static readonly TimeSpan LockTimeout = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// The owner waits longer, so that strangers who keep the account busy cannot shut them out. Still less
    /// than the delay of a failed login, which hides it.
    /// </summary>
    private static readonly TimeSpan KnownDeviceLockTimeout = TimeSpan.FromMilliseconds(1500);

    /// <summary>Hides what was typed in a lock name, which can reach logs.</summary>
    private static readonly byte[] LockNameKey = RandomNumberGenerator.GetBytes(32);

    private readonly IRepository<User, long> _userRepository;
    private readonly IRepository<Tenant> _tenantRepository;
    private readonly UserManager _userManager;
    private readonly IAppLock _appLock;
    private readonly IRepository<UserLoginAttempt, long> _loginAttemptRepository;
    private readonly IClientInfoProvider _clientInfoProvider;
    private readonly KnownDeviceManager _knownDeviceManager;

    public PasswordLoginManager(
        IRepository<User, long> userRepository,
        IRepository<Tenant> tenantRepository,
        UserManager userManager,
        IAppLock appLock,
        IRepository<UserLoginAttempt, long> loginAttemptRepository,
        IClientInfoProvider clientInfoProvider,
        KnownDeviceManager knownDeviceManager)
    {
        _userRepository = userRepository;
        _tenantRepository = tenantRepository;
        _userManager = userManager;
        _appLock = appLock;
        _loginAttemptRepository = loginAttemptRepository;
        _clientInfoProvider = clientInfoProvider;
        _knownDeviceManager = knownDeviceManager;
    }

    /// <summary>The user name of a patient's account, made from the phone number.</summary>
    /// <param name="normalizedPhone">A number from <see cref="PhoneNumbers.TryNormalize"/>.</param>
    public static string GetPatientUserName(string normalizedPhone) => "p." + normalizedPhone.TrimStart('+');

    /// <summary>The accounts that log in to the portal with this phone number, one per clinic.</summary>
    public static Expression<Func<User, bool>> PortalAccounts(string normalizedPhone) =>
        u => u.PhoneNumber == normalizedPhone &&
             (u.UserType == UserType.Applicant ||
              u.UserType == UserType.Doctor ||
              u.UserType == UserType.Receptionist);

    /// <param name="normalizedUserName">From <see cref="GetPatientUserName"/>, normalized.</param>
    public static Expression<Func<User, bool>> PatientAccounts(string normalizedUserName) =>
        u => u.TenantId == null && u.UserType == UserType.Patient && u.NormalizedUserName == normalizedUserName;

    /// <summary>Held by everything that reads and then changes the failure count of an account.</summary>
    public static string GetAccountLockName(long userId) => "Login:user:" + userId.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Doctors, receptionists and applicants by phone number; platform staff by user name or email.
    /// </summary>
    [UnitOfWork]
    public virtual Task<List<LoginAccount>> VerifyPortalAsync(string login, string password, LoginDevice device = null)
    {
        if (PhoneNumbers.TryNormalize(login, out var phone))
        {
            return VerifyAsync(phone, password, PortalAccounts(phone), device);
        }

        var name = _userManager.NormalizeName(login.Trim());
        var email = _userManager.NormalizeEmail(login.Trim());

        return VerifyAsync(name, password, u => u.TenantId == null && u.UserType == UserType.PlatformStaff &&
            (u.NormalizedUserName == name || u.NormalizedEmailAddress == email), device);
    }

    /// <summary>
    /// Whether this is the password of a user who is signed in already. A wrong one counts like a failed login, so call it
    /// outside a unit of work that may fail.
    /// </summary>
    [UnitOfWork]
    public virtual async Task<bool> CheckPasswordAsync(long userId, string password)
    {
        var account = await VerifyAsync(
            userId.ToString(CultureInfo.InvariantCulture), password, u => u.Id == userId, null);

        return account.Count == 1;
    }

    [UnitOfWork]
    public virtual Task<List<LoginAccount>> VerifyPatientAsync(
        string phoneNumber, string password, LoginDevice device = null)
    {
        // Text that is not a phone number goes through the same steps and finds nothing.
        var userName = PhoneNumbers.TryNormalize(phoneNumber, out var phone)
            ? _userManager.NormalizeName(GetPatientUserName(phone))
            : null;

        return VerifyAsync(userName ?? phoneNumber, password,
            userName != null ? PatientAccounts(userName) : u => false, device);
    }

    private async Task<List<LoginAccount>> VerifyAsync(
        string lockKey, string password, Expression<Func<User, bool>> which, LoginDevice device)
    {
        List<User> candidates;
        using (CurrentUnitOfWork.DisableFilter(AbpDataFilters.MayHaveTenant))
        {
            var users = await _userRepository.GetAllAsync();
            var ids = await users.Where(which).Select(u => u.Id).OrderBy(id => id).ToListAsync();

            var timeout = await _knownDeviceManager.IsKnownAsync(device?.Presented, ids)
                ? KnownDeviceLockTimeout
                : LockTimeout;

            if (!await TryLockAsync(ids, lockKey, timeout))
            {
                return new List<LoginAccount>();
            }

            // Read after the locks, so that the failure counts are current.
            candidates = await users.Where(which).Where(u => ids.Contains(u.Id)).OrderBy(u => u.Id).ToListAsync();
        }

        if (candidates.Count == 0)
        {
            _dummyHash ??= _userManager.PasswordHasher.HashPassword(new User(), SecretToken.Create());
            _userManager.PasswordHasher.VerifyHashedPassword(new User(), _dummyHash, password);
        }

        // Read after the locks, like the failure counts of the accounts.
        var known = await _knownDeviceManager.FindAsync(device?.Presented, candidates);
        var unlocked = new List<User>();
        var matched = new List<User>();
        foreach (var user in candidates)
        {
            await InTenantOfAsync(user, async () =>
            {
                if (!await _userManager.IsLockedOutAsync(user))
                {
                    unlocked.Add(user);
                }
            });

            var verification = _userManager.PasswordHasher.VerifyHashedPassword(user, user.Password, password);
            if (verification != PasswordVerificationResult.Failed)
            {
                matched.Add(user);
            }
        }

        // A password that fits one of the person's accounts is not a wrong guess at the others. That it is the person's
        // must be certain: anyone's phone can be given to a receptionist, with a password that a doctor chooses.
        if (!matched.Any(IsOfThePhoneOwner))
        {
            foreach (var user in candidates.Except(matched))
            {
                await InTenantOfAsync(user, () => known.TryGetValue(user.Id, out var knownDevice)
                    ? CountDeviceFailureAsync(user, knownDevice)
                    : CountFailureAsync(user, unlocked.Contains(user)));
            }
        }

        if (matched.Count == 0)
        {
            return new List<LoginAccount>();
        }

        var tenantIds = matched.Where(u => u.TenantId.HasValue).Select(u => u.TenantId.Value).ToList();
        var clinics = await (await _tenantRepository.GetAllAsync())
            .Where(t => tenantIds.Contains(t.Id) && t.IsActive)
            .ToDictionaryAsync(t => t.Id, t => t.Name);

        var accounts = new List<LoginAccount>();
        foreach (var user in matched)
        {
            string clinicName = null;
            var refusal =
                // A lockout that strangers caused does not stop a known device.
                !unlocked.Contains(user) && !known.ContainsKey(user.Id) ? AbpLoginResultType.LockedOut :
                !user.IsActive ? AbpLoginResultType.UserIsNotActive :
                user.TenantId.HasValue && !clinics.TryGetValue(user.TenantId.Value, out clinicName)
                    ? AbpLoginResultType.TenantIsNotActive
                    : (AbpLoginResultType?)null;

            if (refusal.HasValue)
            {
                await InTenantOfAsync(user, () => RecordFailureAsync(user, refusal.Value));
                continue;
            }

            // While locked, the count stays: the lockout still holds for everyone else.
            if (unlocked.Contains(user))
            {
                await InTenantOfAsync(user, () => _userManager.ResetAccessFailedCountAsync(user));
            }

            accounts.Add(new LoginAccount(user, clinicName));
        }

        if (device != null && accounts.Count > 0)
        {
            device.Issued = await _knownDeviceManager.RememberAsync(
                device.Presented, accounts.Select(a => a.User).ToList());
        }

        return accounts;
    }

    private static bool IsOfThePhoneOwner(User user)
    {
        return user.UserType != UserType.Receptionist || user.IsPhoneNumberConfirmed;
    }

    /// <summary>A known device fails on its own count, and leaves that of the account alone.</summary>
    private async Task CountDeviceFailureAsync(User user, KnownDevice device)
    {
        await _knownDeviceManager.CountFailureAsync(device, _userManager.Options.Lockout.MaxFailedAccessAttempts);
        await RecordFailureAsync(user, AbpLoginResultType.InvalidPassword);
    }

    private async Task CountFailureAsync(User user, bool wasUnlocked)
    {
        if (!wasUnlocked)
        {
            await RecordFailureAsync(user, AbpLoginResultType.LockedOut);
            return;
        }

        await _userManager.AccessFailedAsync(user);
        if (await _userManager.IsLockedOutAsync(user))
        {
            Logger.Warn($"User {user.Id} is locked after too many failed logins.");
        }

        await RecordFailureAsync(user, AbpLoginResultType.InvalidPassword);
    }

    /// <summary>Only for accounts that exist, and without what was typed, which may be a phone number.</summary>
    private Task RecordFailureAsync(User user, AbpLoginResultType result)
    {
        return _loginAttemptRepository.InsertAsync(new UserLoginAttempt
        {
            TenantId = user.TenantId,
            UserId = user.Id,
            ClientIpAddress = _clientInfoProvider.ClientIpAddress,
            Result = result
        });
    }

    /// <summary>
    /// Parallel attempts on an account take turns, or each would read the same failure count and lockout would
    /// never start. The lock is on the account, because many spellings of a name lead to the same one.
    /// </summary>
    private async Task<bool> TryLockAsync(List<long> userIds, string typed, TimeSpan timeout)
    {
        var names = userIds.Count > 0
            ? userIds.Select(GetAccountLockName)
            : new[] { "Login:none:" + Convert.ToHexString(HMACSHA256.HashData(LockNameKey, Encoding.UTF8.GetBytes(typed))) };

        try
        {
            foreach (var name in names)
            {
                await _appLock.AcquireAsync(name, timeout);
            }

            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    /// <summary>Runs with the tenant and the lockout settings of the user, and saves before leaving them.</summary>
    private async Task InTenantOfAsync(User user, Func<Task> action)
    {
        using (CurrentUnitOfWork.SetTenantId(user.TenantId))
        {
            await _userManager.InitializeOptionsAsync(user.TenantId);
            await action();
            await CurrentUnitOfWork.SaveChangesAsync();
        }
    }
}

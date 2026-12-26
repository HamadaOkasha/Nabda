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

    /// <summary>Hides what was typed in a lock name, which can reach logs.</summary>
    private static readonly byte[] LockNameKey = RandomNumberGenerator.GetBytes(32);

    private readonly IRepository<User, long> _userRepository;
    private readonly IRepository<Tenant> _tenantRepository;
    private readonly UserManager _userManager;
    private readonly IAppLock _appLock;

    public PasswordLoginManager(
        IRepository<User, long> userRepository,
        IRepository<Tenant> tenantRepository,
        UserManager userManager,
        IAppLock appLock)
    {
        _userRepository = userRepository;
        _tenantRepository = tenantRepository;
        _userManager = userManager;
        _appLock = appLock;
    }

    /// <summary>The user name of a patient's account, made from the phone number.</summary>
    /// <param name="normalizedPhone">A number from <see cref="PhoneNumbers.TryNormalize"/>.</param>
    public static string GetPatientUserName(string normalizedPhone) => "p." + normalizedPhone.TrimStart('+');

    /// <summary>
    /// Doctors, receptionists and applicants by phone number; platform staff by user name or email.
    /// </summary>
    [UnitOfWork]
    public virtual Task<List<LoginAccount>> VerifyPortalAsync(string login, string password)
    {
        if (PhoneNumbers.TryNormalize(login, out var phone))
        {
            return VerifyAsync(phone, password, u => u.PhoneNumber == phone &&
                (u.UserType == UserType.Applicant ||
                 u.UserType == UserType.Doctor ||
                 u.UserType == UserType.Receptionist));
        }

        var name = _userManager.NormalizeName(login.Trim());
        var email = _userManager.NormalizeEmail(login.Trim());

        return VerifyAsync(name, password, u => u.TenantId == null && u.UserType == UserType.PlatformStaff &&
            (u.NormalizedUserName == name || u.NormalizedEmailAddress == email));
    }

    [UnitOfWork]
    public virtual Task<List<LoginAccount>> VerifyPatientAsync(string phoneNumber, string password)
    {
        // Text that is not a phone number goes through the same steps and finds nothing.
        var userName = PhoneNumbers.TryNormalize(phoneNumber, out var phone)
            ? _userManager.NormalizeName(GetPatientUserName(phone))
            : null;

        return VerifyAsync(userName ?? phoneNumber, password, u => userName != null &&
            u.TenantId == null && u.UserType == UserType.Patient && u.NormalizedUserName == userName);
    }

    private async Task<List<LoginAccount>> VerifyAsync(
        string lockKey, string password, Expression<Func<User, bool>> which)
    {
        List<User> candidates;
        using (CurrentUnitOfWork.DisableFilter(AbpDataFilters.MayHaveTenant))
        {
            var users = await _userRepository.GetAllAsync();
            var ids = await users.Where(which).Select(u => u.Id).OrderBy(id => id).ToListAsync();

            if (!await TryLockAsync(ids, lockKey))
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

        // A password that fits one of the person's accounts is not a wrong guess at the others.
        if (matched.Count == 0)
        {
            foreach (var user in unlocked)
            {
                await InTenantOfAsync(user, () => _userManager.AccessFailedAsync(user));
            }

            return new List<LoginAccount>();
        }

        var tenantIds = matched.Where(u => u.TenantId.HasValue).Select(u => u.TenantId.Value).ToList();
        var clinics = await (await _tenantRepository.GetAllAsync())
            .Where(t => tenantIds.Contains(t.Id) && t.IsActive)
            .ToDictionaryAsync(t => t.Id, t => t.Name);

        var accounts = new List<LoginAccount>();
        foreach (var user in matched.Intersect(unlocked).Where(u => u.IsActive))
        {
            string clinicName = null;
            if (user.TenantId.HasValue && !clinics.TryGetValue(user.TenantId.Value, out clinicName))
            {
                continue;
            }

            await InTenantOfAsync(user, () => _userManager.ResetAccessFailedCountAsync(user));
            accounts.Add(new LoginAccount(user, clinicName));
        }

        return accounts;
    }

    /// <summary>
    /// Parallel attempts on an account take turns, or each would read the same failure count and lockout would
    /// never start. The lock is on the account, because many spellings of a name lead to the same one.
    /// </summary>
    private async Task<bool> TryLockAsync(List<long> userIds, string typed)
    {
        var names = userIds.Count > 0
            ? userIds.Select(id => "Login:user:" + id.ToString(CultureInfo.InvariantCulture))
            : new[] { "Login:none:" + Convert.ToHexString(HMACSHA256.HashData(LockNameKey, Encoding.UTF8.GetBytes(typed))) };

        try
        {
            foreach (var name in names)
            {
                await _appLock.AcquireAsync(name, LockTimeout);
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

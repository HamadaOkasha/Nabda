using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.IdentityFramework;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Users;
using Nabda.Locking;
using Nabda.Notifications;
using Nabda.Otp;
using Nabda.Outbox;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;

namespace Nabda.Authorization.Login;

/// <summary>
/// Sets a forgotten password for someone who proved with a code that the phone is theirs. Platform staff log in
/// by name, not by phone, and are reset by another administrator.
/// </summary>
/// <remarks>
/// A phone number has one patient account, and one portal account per clinic. A portal reset sets the password
/// of all of them: the phone is what was proven, login by phone tries the password on each, and an account left
/// with the old password would still open with it. Inactive and deleted accounts are left as they are.
/// </remarks>
public class PasswordResetManager : DomainService
{
    private readonly IRepository<User, long> _userRepository;
    private readonly UserManager _userManager;
    private readonly OtpManager _otpManager;
    private readonly RefreshTokenManager _refreshTokenManager;
    private readonly IAppLock _appLock;
    private readonly IOutbox _outbox;

    public PasswordResetManager(
        IRepository<User, long> userRepository,
        UserManager userManager,
        OtpManager otpManager,
        RefreshTokenManager refreshTokenManager,
        IAppLock appLock,
        IOutbox outbox)
    {
        _userRepository = userRepository;
        _userManager = userManager;
        _otpManager = otpManager;
        _refreshTokenManager = refreshTokenManager;
        _appLock = appLock;
        _outbox = outbox;

        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    public static OtpPurpose GetPurpose(LoginClient client)
    {
        return client == LoginClient.Patient ? OtpPurpose.PatientPasswordReset : OtpPurpose.PasswordReset;
    }

    /// <summary>
    /// Uses up the proof and changes the password, in one transaction. A password that breaks the rules is
    /// refused first, so the proof stays usable.
    /// </summary>
    /// <returns>
    /// False if the proof cannot be used. True otherwise, whether or not the phone has an account to change.
    /// </returns>
    [UnitOfWork(isTransactional: true)]
    public virtual async Task<bool> SetPasswordAsync(string proof, LoginClient client, string password)
    {
        await CheckPasswordRulesAsync(password);

        var phone = await _otpManager.ConsumeAsync(proof, GetPurpose(client));
        if (phone == null)
        {
            return false;
        }

        var users = await LockAccountsAsync(client == LoginClient.Patient
            ? PasswordLoginManager.PatientAccounts(
                _userManager.NormalizeName(PasswordLoginManager.GetPatientUserName(phone)))
            : PasswordLoginManager.PortalAccounts(phone));

        // All before the first change of a user, so that locks are always taken in the same order.
        foreach (var user in users)
        {
            await _refreshTokenManager.RevokeAllForUserAsync(user.Id, RefreshTokenRevokeReason.PasswordChanged);
        }

        foreach (var user in users)
        {
            using (CurrentUnitOfWork.SetTenantId(user.TenantId))
            {
                await _userManager.InitializeOptionsAsync(user.TenantId);
                (await _userManager.ChangePasswordAsync(user, password)).CheckErrors(LocalizationManager);
                (await _userManager.UpdateSecurityStampAsync(user)).CheckErrors(LocalizationManager);

                user.IsPhoneNumberConfirmed = true;
                user.AccessFailedCount = 0;
                user.LockoutEndDateUtc = null;
                await CurrentUnitOfWork.SaveChangesAsync();
            }
        }

        if (users.Count > 0)
        {
            using (CurrentUnitOfWork.SetTenantId(null))
            {
                await _outbox.EnqueueAsync(
                    PasswordChangedNotification.Type,
                    new PasswordChangedNotification.Payload(
                        users[0].Id, users[0].TenantId, CultureInfo.CurrentUICulture.Name));
            }
        }

        return true;
    }

    private async Task CheckPasswordRulesAsync(string password)
    {
        await _userManager.InitializeOptionsAsync(null);

        foreach (var validator in _userManager.PasswordValidators)
        {
            (await validator.ValidateAsync(_userManager, new User(), password)).CheckErrors(LocalizationManager);
        }
    }

    /// <summary>The active accounts, under the locks that keep logins from counting failures meanwhile.</summary>
    private async Task<List<User>> LockAccountsAsync(Expression<Func<User, bool>> which)
    {
        using (CurrentUnitOfWork.DisableFilter(AbpDataFilters.MayHaveTenant))
        {
            var users = (await _userRepository.GetAllAsync()).Where(which).Where(u => u.IsActive);
            var ids = await users.Select(u => u.Id).OrderBy(id => id).ToListAsync();

            foreach (var id in ids)
            {
                await _appLock.AcquireAsync(PasswordLoginManager.GetAccountLockName(id));
            }

            return await users.Where(u => ids.Contains(u.Id)).OrderBy(u => u.Id).ToListAsync();
        }
    }
}

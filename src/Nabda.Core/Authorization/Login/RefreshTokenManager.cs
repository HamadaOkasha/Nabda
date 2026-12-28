using Abp.Configuration;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.Extensions;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Users;
using Nabda.Configuration;
using Nabda.Locking;
using System;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;

namespace Nabda.Authorization.Login;

/// <summary>
/// The refresh tokens of signed-in sessions. Only the hash of a token is stored, and a token is never logged.
/// Every change to a family happens under its lock.
/// </summary>
public class RefreshTokenManager : DomainService
{
    /// <summary>
    /// A replaced token used again this soon is taken for a repeated request, not a stolen token: two tabs, or a page
    /// that was closed or lost its connection before the answer with the new token came.
    /// </summary>
    public static readonly TimeSpan RetryWindow = TimeSpan.FromSeconds(10);

    private readonly IRepository<RefreshToken, long> _tokenRepository;
    private readonly LoginAccountChecker _accountChecker;
    private readonly IAppLock _appLock;

    public RefreshTokenManager(
        IRepository<RefreshToken, long> tokenRepository,
        LoginAccountChecker accountChecker,
        IAppLock appLock)
    {
        _tokenRepository = tokenRepository;
        _accountChecker = accountChecker;
        _appLock = appLock;
    }

    /// <summary>Starts a session for a user whose password was just verified.</summary>
    [UnitOfWork]
    public virtual async Task<IssuedRefreshToken> IssueAsync(
        User user, LoginClient client, bool rememberMe, string deviceName)
    {
        var (_, maximum) = await GetLifetimesAsync(client, rememberMe);

        var (_, issued) = await InsertAsync(new RefreshToken
        {
            UserId = user.Id,
            TenantId = user.TenantId,
            FamilyId = Guid.NewGuid(),
            FamilyExpiresAt = Clock.Now.Add(maximum),
            SecurityStampHash = SecretToken.Hash(user.SecurityStamp),
            Client = client,
            RememberMe = rememberMe,
            DeviceName = deviceName?.Truncate(RefreshToken.MaxDeviceNameLength)
        });

        return issued;
    }

    /// <summary>Replaces a token with a new one of the same family.</summary>
    [UnitOfWork]
    public virtual async Task<RefreshResult> RotateAsync(string token, LoginClient client)
    {
        var familyId = await FindFamilyIdAsync(token, client);
        if (familyId == null)
        {
            return RefreshResult.Invalid();
        }

        await LockFamilyAsync(familyId.Value);

        // Read after the lock: a parallel request may have just used this token.
        var hash = SecretToken.Hash(token);
        var current = await (await _tokenRepository.GetAllAsync()).SingleAsync(t => t.TokenHash == hash);
        var now = Clock.Now;

        var isRepeated = current.RevokedAt != null;
        // Without a living token the session has ended, such as by signing out
        if (isRepeated &&
            (current.RevokeReason != RefreshTokenRevokeReason.Rotated || !await IsAliveAsync(current.FamilyId)))
        {
            return RefreshResult.Invalid();
        }

        if (isRepeated && now - current.RevokedAt.Value > RetryWindow)
        {
            Logger.Warn($"A used refresh token was presented again. Revoking the session of user {current.UserId}.");
            await RevokeAsync(t => t.FamilyId == current.FamilyId, RefreshTokenRevokeReason.Reuse);
            return RefreshResult.Invalid();
        }

        if (current.ExpiresAt <= now)
        {
            return RefreshResult.Invalid();
        }

        var (_, failure) = await _accountChecker.CheckAsync(current.UserId, current.TenantId, current.SecurityStampHash);
        if (failure != null)
        {
            await RevokeAsync(t => t.FamilyId == current.FamilyId, failure.Value);
            return RefreshResult.Invalid();
        }

        var (next, issued) = await InsertAsync(new RefreshToken
        {
            UserId = current.UserId,
            TenantId = current.TenantId,
            FamilyId = current.FamilyId,
            FamilyExpiresAt = current.FamilyExpiresAt,
            SecurityStampHash = current.SecurityStampHash,
            Client = current.Client,
            RememberMe = current.RememberMe,
            DeviceName = current.DeviceName
        });

        // A repeated request gets a token of its own, and does not make the window longer
        if (isRepeated)
        {
            Logger.Info($"A refresh token of user {current.UserId} was used again within the time for retries.");
        }
        else
        {
            current.RevokedAt = now;
            current.RevokeReason = RefreshTokenRevokeReason.Rotated;
            current.ReplacedById = next.Id;
            await CurrentUnitOfWork.SaveChangesAsync();
        }

        return RefreshResult.Success(issued);
    }

    /// <summary>Ends the session the token belongs to, for signing out.</summary>
    [UnitOfWork]
    public virtual async Task RevokeFamilyAsync(string token, LoginClient client)
    {
        var familyId = await FindFamilyIdAsync(token, client);
        if (familyId != null)
        {
            await RevokeAsync(t => t.FamilyId == familyId.Value, RefreshTokenRevokeReason.Logout);
        }
    }

    /// <summary>
    /// Ends all sessions of a user. Call it before changing the user, so that locks are always taken in the same order.
    /// </summary>
    [UnitOfWork]
    public virtual Task RevokeAllForUserAsync(long userId, RefreshTokenRevokeReason reason)
    {
        return RevokeAsync(t => t.UserId == userId, reason);
    }

    /// <summary>Ends all sessions of a clinic.</summary>
    [UnitOfWork]
    public virtual Task RevokeAllForTenantAsync(int tenantId, RefreshTokenRevokeReason reason)
    {
        return RevokeAsync(t => t.TenantId == tenantId, reason);
    }

    private async Task<Guid?> FindFamilyIdAsync(string token, LoginClient client)
    {
        var hash = SecretToken.Hash(token);

        return await (await _tokenRepository.GetAllAsync())
            .Where(t => t.TokenHash == hash && t.Client == client)
            .Select(t => (Guid?)t.FamilyId)
            .FirstOrDefaultAsync();
    }

    private async Task<bool> IsAliveAsync(Guid familyId)
    {
        return await (await _tokenRepository.GetAllAsync())
            .AnyAsync(t => t.FamilyId == familyId && t.RevokedAt == null);
    }

    private Task LockFamilyAsync(Guid familyId)
    {
        return _appLock.AcquireAsync("RefreshTokenFamily:" + familyId.ToString("N"));
    }

    private async Task RevokeAsync(Expression<Func<RefreshToken, bool>> which, RefreshTokenRevokeReason reason)
    {
        var familyIds = await (await _tokenRepository.GetAllAsync())
            .Where(which)
            .Where(t => t.RevokedAt == null)
            .Select(t => t.FamilyId)
            .Distinct()
            .ToListAsync();

        foreach (var familyId in familyIds.OrderBy(id => id))
        {
            await LockFamilyAsync(familyId);
        }

        // Read again after the locks: a rotation that held one may have added a token.
        var tokens = await (await _tokenRepository.GetAllAsync())
            .Where(t => familyIds.Contains(t.FamilyId) && t.RevokedAt == null)
            .ToListAsync();

        foreach (var token in tokens)
        {
            token.RevokedAt = Clock.Now;
            token.RevokeReason = reason;
        }

        await CurrentUnitOfWork.SaveChangesAsync();
    }

    /// <summary>Gives the row its secret and expiry, and stores it.</summary>
    private async Task<(RefreshToken Entity, IssuedRefreshToken Issued)> InsertAsync(RefreshToken entity)
    {
        var (idle, _) = await GetLifetimesAsync(entity.Client, entity.RememberMe);
        var idleEnd = Clock.Now.Add(idle);
        var token = SecretToken.Create();

        entity.TokenHash = SecretToken.Hash(token);
        entity.ExpiresAt = idleEnd < entity.FamilyExpiresAt ? idleEnd : entity.FamilyExpiresAt;

        await _tokenRepository.InsertAndGetIdAsync(entity);

        return (entity, new IssuedRefreshToken
        {
            Token = token,
            UserId = entity.UserId,
            TenantId = entity.TenantId,
            RememberMe = entity.RememberMe,
            ExpiresAt = entity.ExpiresAt
        });
    }

    /// <returns>How long a session lasts without use, and at most.</returns>
    private async Task<(TimeSpan Idle, TimeSpan Maximum)> GetLifetimesAsync(LoginClient client, bool rememberMe)
    {
        if (client == LoginClient.Patient)
        {
            return (
                TimeSpan.FromDays(await GetNumberAsync(AppSettingNames.PatientSessionIdleDays)),
                TimeSpan.FromDays(await GetNumberAsync(AppSettingNames.PatientSessionMaxDays)));
        }

        if (rememberMe)
        {
            return (
                TimeSpan.FromDays(await GetNumberAsync(AppSettingNames.PortalRememberedIdleDays)),
                TimeSpan.FromDays(await GetNumberAsync(AppSettingNames.PortalRememberedMaxDays)));
        }

        var hours = TimeSpan.FromHours(await GetNumberAsync(AppSettingNames.PortalSessionHours));
        return (hours, hours);
    }

    private Task<int> GetNumberAsync(string settingName)
    {
        return SettingManager.GetSettingValueForApplicationAsync<int>(settingName);
    }
}

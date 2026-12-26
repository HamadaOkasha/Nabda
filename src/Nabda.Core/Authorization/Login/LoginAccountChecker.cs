using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Users;
using Nabda.MultiTenancy;
using System.Threading.Tasks;

namespace Nabda.Authorization.Login;

/// <summary>
/// Checks again that an account may still sign in, after its password was verified earlier.
/// </summary>
public class LoginAccountChecker : DomainService
{
    private readonly IRepository<User, long> _userRepository;
    private readonly IRepository<Tenant> _tenantRepository;

    public LoginAccountChecker(IRepository<User, long> userRepository, IRepository<Tenant> tenantRepository)
    {
        _userRepository = userRepository;
        _tenantRepository = tenantRepository;
    }

    /// <returns>The user, or the reason why the account may not sign in.</returns>
    public async Task<(User User, RefreshTokenRevokeReason? Failure)> CheckAsync(
        long userId, int? tenantId, string securityStampHash)
    {
        if (tenantId.HasValue)
        {
            var isTenantActive = await (await _tenantRepository.GetAllAsync())
                .AnyAsync(t => t.Id == tenantId.Value && t.IsActive);

            if (!isTenantActive)
            {
                return (null, RefreshTokenRevokeReason.TenantInactive);
            }
        }

        User user;
        using (CurrentUnitOfWork.SetTenantId(tenantId))
        {
            // Not tracked, so that the current values are read from the database.
            user = await (await _userRepository.GetAllAsync())
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == userId);
        }

        if (user == null || !user.IsActive)
        {
            return (null, RefreshTokenRevokeReason.UserInactive);
        }

        if (SecretToken.Hash(user.SecurityStamp) != securityStampHash)
        {
            return (null, RefreshTokenRevokeReason.SecurityStampChanged);
        }

        return (user, null);
    }
}

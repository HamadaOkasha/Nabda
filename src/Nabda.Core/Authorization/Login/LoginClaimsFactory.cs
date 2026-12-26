using Abp.Domain.Services;
using Abp.Domain.Uow;
using Nabda.Authorization.Users;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;

namespace Nabda.Authorization.Login;

/// <summary>The claims that go into the access token of a signed-in user.</summary>
public class LoginClaimsFactory : DomainService
{
    private readonly UserManager _userManager;
    private readonly UserClaimsPrincipalFactory _principalFactory;

    public LoginClaimsFactory(UserManager userManager, UserClaimsPrincipalFactory principalFactory)
    {
        _userManager = userManager;
        _principalFactory = principalFactory;
    }

    [UnitOfWork]
    public virtual async Task<List<Claim>> CreateAsync(long userId, int? tenantId)
    {
        using (CurrentUnitOfWork.SetTenantId(tenantId))
        {
            var user = await _userManager.GetUserByIdAsync(userId);
            var principal = await _principalFactory.CreateAsync(user);

            // The security stamp stays on the server.
            var claims = principal.Claims
                .Where(c => c.Type != _userManager.Options.ClaimsIdentity.SecurityStampClaimType)
                .ToList();
            claims.Add(new Claim(NabdaClaimTypes.UserType, user.UserType.ToString()));

            return claims;
        }
    }
}

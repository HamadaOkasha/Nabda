using Abp.Domain.Services;
using Abp.Domain.Uow;
using Nabda.Authorization.Users;
using Nabda.Data;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;

namespace Nabda.Authorization.Login;

/// <summary>The claims that go into the access token of a signed-in user.</summary>
public class LoginClaimsFactory : DomainService
{
    private readonly UserManager _userManager;
    private readonly UserClaimsPrincipalFactory _principalFactory;

    private readonly IDoctorIdLookup _doctorIdLookup;

    public LoginClaimsFactory(
        UserManager userManager, UserClaimsPrincipalFactory principalFactory, IDoctorIdLookup doctorIdLookup)
    {
        _doctorIdLookup = doctorIdLookup;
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

            if (user.UserType is UserType.Doctor or UserType.Applicant &&
                await _doctorIdLookup.FindAsync(user) is { } doctorId)
            {
                claims.Add(new Claim(NabdaClaimTypes.DoctorId, doctorId.ToString(CultureInfo.InvariantCulture)));
            }

            return claims;
        }
    }
}

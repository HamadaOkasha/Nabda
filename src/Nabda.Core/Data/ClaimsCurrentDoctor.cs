using Abp.Dependency;
using Abp.Runtime.Session;
using Nabda.Authorization.Login;
using Nabda.Authorization.Users;
using System.Globalization;

namespace Nabda.Data;

/// <summary>
/// The doctor named by the access token, and by nothing else in a request. Null for patients, receptionists,
/// platform staff and background jobs, which have no such token.
/// </summary>
public class ClaimsCurrentDoctor : ICurrentDoctor, ITransientDependency
{
    private readonly IPrincipalAccessor _principalAccessor;

    public ClaimsCurrentDoctor(IPrincipalAccessor principalAccessor)
    {
        _principalAccessor = principalAccessor;
    }

    public int? DoctorId
    {
        get
        {
            var principal = _principalAccessor.Principal;
            var userType = principal?.FindFirst(NabdaClaimTypes.UserType)?.Value;
            if (userType != nameof(UserType.Doctor) && userType != nameof(UserType.Applicant))
            {
                return null;
            }

            return int.TryParse(principal.FindFirst(NabdaClaimTypes.DoctorId)?.Value,
                NumberStyles.None, CultureInfo.InvariantCulture, out var doctorId)
                ? doctorId
                : null;
        }
    }
}

using Abp.Authorization;
using Nabda.Authorization.Roles;
using Nabda.Authorization.Users;

namespace Nabda.Authorization;

public class PermissionChecker : PermissionChecker<Role, User>
{
    public PermissionChecker(UserManager userManager)
        : base(userManager)
    {
    }
}

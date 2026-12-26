using Abp.AspNetCore.Mvc.Controllers;
using Abp.IdentityFramework;
using Microsoft.AspNetCore.Identity;

namespace Nabda.Controllers
{
    public abstract class NabdaControllerBase : AbpController
    {
        protected NabdaControllerBase()
        {
            LocalizationSourceName = NabdaConsts.LocalizationSourceName;
        }

        protected void CheckErrors(IdentityResult identityResult)
        {
            identityResult.CheckErrors(LocalizationManager);
        }
    }
}

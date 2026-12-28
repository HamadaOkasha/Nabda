using Abp.Configuration;
using Abp.Localization;
using Abp.Runtime.Session;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.DependencyInjection;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Startup
{
    /// <summary>
    /// The language a signed-in user has saved, or the default. ABP's own provider keeps no choice that equals the
    /// default, so it would take Arabic for "nothing chosen" and save the language of a cookie or header instead.
    /// </summary>
    public class UserLanguageProvider : RequestCultureProvider
    {
        public override async Task<ProviderCultureResult> DetermineProviderCultureResult(HttpContext httpContext)
        {
            var session = httpContext.RequestServices.GetRequiredService<IAbpSession>();
            if (session.UserId == null)
            {
                return null;
            }

            var settings = httpContext.RequestServices.GetRequiredService<ISettingManager>();
            return new ProviderCultureResult(await settings.GetSettingValueForUserAsync(
                LocalizationSettingNames.DefaultLanguage, session.TenantId, session.UserId.Value));
        }
    }
}

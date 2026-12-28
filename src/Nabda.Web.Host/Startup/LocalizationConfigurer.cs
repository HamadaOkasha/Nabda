using Abp.AspNetCore.Localization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Localization;
using System.Linq;

namespace Nabda.Web.Host.Startup
{
    public static class LocalizationConfigurer
    {
        /// <summary>
        /// A user gets the saved language. A visitor gets the one the portal asks for in its header, or else the
        /// default, Arabic. The browser's language does not count, and neither does ASP.NET's culture cookie: the
        /// portal does not set it, and other sites on the same host name do.
        /// </summary>
        public static void UseChosenLanguage(RequestLocalizationOptions options)
        {
            var providers = options.RequestCultureProviders;
            foreach (var provider in providers
                .Where(p => p is AcceptLanguageHeaderRequestCultureProvider || p is CookieRequestCultureProvider)
                .ToList())
            {
                providers.Remove(provider);
            }

            for (var i = 0; i < providers.Count; i++)
            {
                if (providers[i] is AbpUserRequestCultureProvider)
                {
                    providers[i] = new UserLanguageProvider();
                }
            }
        }
    }
}

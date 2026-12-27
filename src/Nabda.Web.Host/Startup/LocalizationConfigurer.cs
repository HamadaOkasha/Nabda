using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Localization;
using System.Linq;

namespace Nabda.Web.Host.Startup
{
    public static class LocalizationConfigurer
    {
        /// <summary>
        /// A visitor who has not chosen a language gets the default, Arabic, whatever language the browser asks for.
        /// </summary>
        public static void IgnoreBrowserLanguage(RequestLocalizationOptions options)
        {
            foreach (var provider in options.RequestCultureProviders.OfType<AcceptLanguageHeaderRequestCultureProvider>().ToList())
            {
                options.RequestCultureProviders.Remove(provider);
            }
        }
    }
}

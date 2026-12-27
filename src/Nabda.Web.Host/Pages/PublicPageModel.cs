using Abp.Auditing;
using Abp.Localization;
using Abp.Localization.Sources;
using Abp.Web.Models;
using Microsoft.AspNetCore.Mvc.RazorPages;
using System.Globalization;

namespace Nabda.Web.Host.Pages
{
    /// <summary>
    /// What the shared layout shows. Every public page derives from it. A page gets its data from application
    /// services and holds no business rules.
    /// </summary>
    [DisableAuditing] // Page views would fill the audit log
    [DontWrapResult] // A failure gets the error page, not ABP's JSON envelope
    public abstract class PublicPageModel : PageModel
    {
        private readonly ILocalizationSource _texts;
        private readonly PublicSiteAddress _address;

        protected PublicPageModel(ILocalizationManager localizationManager, PublicSiteAddress address)
        {
            _texts = localizationManager.GetSource(NabdaConsts.LocalizationSourceName);
            _address = address;
        }

        public abstract string Title { get; }

        public abstract string Description { get; }

        /// <summary>False for a page that must not be indexed even in production. It then has no canonical link.</summary>
        public virtual bool IsIndexable => true;

        public string Language => CultureInfo.CurrentUICulture.Name;

        public string L(string name)
        {
            return _texts.GetString(name);
        }

        /// <summary>A text in a language other than the page's.</summary>
        public string L(string name, string language)
        {
            return _texts.GetString(name, CultureInfo.GetCultureInfo(language));
        }

        /// <summary>This page in the given language: the path without its language, after the new one.</summary>
        public string PathIn(string language)
        {
            var rest = (Request.Path.Value ?? "").Trim('/');
            var slash = rest.IndexOf('/');
            return "/" + language + (slash < 0 ? "" : rest.Substring(slash));
        }

        public string AddressIn(string language)
        {
            return _address.Root + PathIn(language);
        }
    }
}

using Abp.Auditing;
using Abp.Localization;
using Abp.Localization.Sources;
using Abp.Web.Models;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Nabda.PublicPages;
using System;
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

        /// <summary>What a link to the page shows when it is shared: a file of the public site.</summary>
        public virtual string ShareImagePath => "/public/img/apple-touch-icon.png";

        /// <summary>Schema.org data as JSON, which must say what the page shows. Null for none.</summary>
        public virtual string StructuredData => null;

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
        public virtual string PathIn(string language)
        {
            var rest = (Request.Path.Value ?? "").Trim('/');
            var slash = rest.IndexOf('/');
            return "/" + language + (slash < 0 ? "" : rest.Substring(slash));
        }

        public string AddressIn(string language)
        {
            return Address(PathIn(language));
        }

        public string Address(string path)
        {
            return _address.Root + path;
        }

        /// <summary>A text with {0} and so on, filled in as the page's language writes numbers.</summary>
        public string Format(string name, params object[] values)
        {
            return string.Format(CultureInfo.CurrentCulture, L(name), values);
        }

        public string Time(TimeOnly time)
        {
            return time.ToString("h:mm tt", CultureInfo.CurrentCulture);
        }

        public string Price(decimal price)
        {
            return price == 0 ? L("PublicFree") : Format("PublicPrice", price.ToString("#,0.##", CultureInfo.CurrentCulture));
        }

        /// <summary>As people in Egypt write it. The link keeps the international form.</summary>
        public string LocalPhone(string phone)
        {
            return phone.StartsWith("+20", StringComparison.Ordinal) ? "0" + phone.Substring(3) : phone;
        }
    }
}

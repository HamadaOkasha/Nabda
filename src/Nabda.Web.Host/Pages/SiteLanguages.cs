using System;
using System.Globalization;

namespace Nabda.Web.Host.Pages
{
    /// <summary>
    /// The languages of the public site. A page's language is the first part of its address.
    /// </summary>
    public static class SiteLanguages
    {
        public const string Arabic = "ar";

        public const string English = "en";

        public const string Default = Arabic;

        public static readonly string[] All = { Arabic, English };

        /// <summary>The default language for an address that names none.</summary>
        public static string FromPath(string path)
        {
            var first = (path ?? "").TrimStart('/').Split('/')[0];
            return string.Equals(first, English, StringComparison.OrdinalIgnoreCase) ? English : Default;
        }

        public static string Other(string language)
        {
            return language == Arabic ? English : Arabic;
        }

        public static string Direction(string language)
        {
            return language == Arabic ? "rtl" : "ltr";
        }

        /// <summary>For dates and numbers. The texts are chosen by the language alone.</summary>
        public static CultureInfo FormattingCulture(string language)
        {
            return CultureInfo.GetCultureInfo(language == Arabic ? "ar-EG" : "en-GB");
        }
    }
}

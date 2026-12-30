using Abp.Auditing;
using Abp.Localization;
using Abp.Localization.Sources;
using Abp.Web.Models;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Nabda.Doctors;
using Nabda.PublicPages;
using Nabda.Services;
using Nabda.Services.Dto;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;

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
        // Arabic stays readable. The characters that could end a script element are still escaped.
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
        };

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

        /// <summary>In the portal, which can be on another host.</summary>
        public string DoctorRegistration => _address.DoctorRegistration(Language);

        /// <inheritdoc cref="DoctorRegistration"/>
        public string ClinicLogin => _address.ClinicLogin(Language);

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

        /// <summary>What a procedure asks, as a name and a text for each thing that it asks.</summary>
        public IReadOnlyList<KeyValuePair<string, string>> RequirementLines(ProcedureRequirementDto requirements)
        {
            var lines = new List<KeyValuePair<string, string>>();
            void Add(string name, string text)
            {
                if (text != null)
                {
                    lines.Add(new KeyValuePair<string, string>(L(name), text));
                }
            }

            if (requirements == null)
            {
                return lines;
            }

            if (requirements.MinAge != null || requirements.MaxAge != null)
            {
                var (key, values) = ProcedureRules.DescribeAges(requirements.MinAge, requirements.MaxAge);
                Add("ProcedureAges", Format(key, values));
            }

            if (requirements.Gender != null)
            {
                var who = L(requirements.Gender == Gender.Male ? "GenderOnly_Male" : "GenderOnly_Female");
                Add("ProcedureFor", who + "\n" + requirements.GenderReason);
            }

            Add("Referral", requirements.ReferralRequired ? L("ReferralNeeded") : null);
            Add("Preparation", requirements.Preparation);
            Add("RequiredDocuments", requirements.RequiredDocuments);
            Add("RequiredTests", requirements.RequiredTests);

            return lines;
        }

        /// <summary>With the title that the platform has approved.</summary>
        protected string SpecialtyWithTitle(DoctorTitle? title, string specialty)
        {
            switch (title)
            {
                case DoctorTitle.Specialist: return Format("PublicTitleSpecialist", specialty);
                case DoctorTitle.Consultant: return Format("PublicTitleConsultant", specialty);
                default: return specialty;
            }
        }

        /// <summary>For <see cref="StructuredData"/>.</summary>
        protected static string ToJson(object data)
        {
            return JsonSerializer.Serialize(data, JsonOptions);
        }

        /// <summary>As people in Egypt write it. The link keeps the international form.</summary>
        public string LocalPhone(string phone)
        {
            return phone.StartsWith("+20", StringComparison.Ordinal) ? "0" + phone.Substring(3) : phone;
        }
    }
}

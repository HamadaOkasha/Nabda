using Abp.Localization;
using Microsoft.AspNetCore.Mvc.Filters;
using Nabda.PublicPages;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Nabda.Web.Host.Pages
{
    /// <summary>
    /// A page for booking or for one appointment. Search engines leave it out, and no cache keeps it. It has no unit of
    /// work: a booking opens its own transaction, and a code is never sent inside one.
    /// </summary>
    public abstract class GuestPageModel : PublicPageModel
    {
        protected GuestPageModel(ILocalizationManager localizationManager, PublicSiteAddress address, GuestCookies cookies)
            : base(localizationManager, address)
        {
            Cookies = cookies;
        }

        protected GuestCookies Cookies { get; }

        public override string Description => L("PublicTrackDescription");

        public override bool IsIndexable => false;

        /// <summary>What is wrong with the request as a whole. Null for nothing.</summary>
        public string Error { get; protected set; }

        /// <summary>What is wrong with a field, by its name.</summary>
        public IDictionary<string, string> FieldErrors { get; } = new Dictionary<string, string>();

        public override void OnPageHandlerExecuting(PageHandlerExecutingContext context)
        {
            Response.Headers["Cache-Control"] = "no-store";
        }

        public string FieldError(string name)
        {
            return FieldErrors.TryGetValue(name, out var error) ? error : null;
        }

        protected void Require(string name, string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                FieldErrors[name] = L("PublicRequiredField");
            }
        }

        public string Day(DateOnly date)
        {
            return date.ToString("dddd d MMMM", CultureInfo.CurrentCulture);
        }

        /// <summary>Without a time of their own, patients come when the session starts.</summary>
        public string TimeOr(TimeOnly? time, TimeOnly sessionStart)
        {
            return time == null ? Format("PublicWithoutTimeShort", Time(sessionStart)) : Time(time.Value);
        }

        public string Policy(int hours)
        {
            return hours == 0 ? L("PublicPolicyUntilStart") : Format("PublicPolicy", hours);
        }
    }
}

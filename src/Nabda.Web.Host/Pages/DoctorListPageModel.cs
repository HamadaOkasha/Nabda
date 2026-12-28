using Abp.Localization;
using Microsoft.AspNetCore.Http;
using Nabda.Doctors;
using Nabda.PublicPages;
using Nabda.PublicPages.Dto;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Nabda.Web.Host.Pages
{
    /// <summary>A page that lists doctors, with _DoctorList.</summary>
    public abstract class DoctorListPageModel : PublicPageModel
    {
        /// <summary>The page number in an address. "page" is a name that Razor Pages keeps for itself.</summary>
        protected const string PageKey = "p";

        protected DoctorListPageModel(ILocalizationManager localizationManager, PublicSiteAddress address)
            : base(localizationManager, address)
        {
        }

        public PublicSearchResultDto Result { get; protected set; }

        /// <summary>From 1.</summary>
        public int Number { get; private set; } = 1;

        public string PathOfNumber(int number)
        {
            return Path(Language, number);
        }

        public override string PathIn(string language)
        {
            return Path(language, Number);
        }

        protected abstract string Path(string language, int number);

        /// <returns>False if there can be no such page.</returns>
        protected bool ReadNumber()
        {
            if (!Request.Query.TryGetValue(PageKey, out var value))
            {
                return true;
            }

            if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                || number < 1 || number > PublicSearchInput.MaxPage)
            {
                return false;
            }

            Number = number;
            return true;
        }

        /// <summary>The first page has no number, so that it has one address only.</summary>
        protected static QueryString WithNumber(QueryString query, int number)
        {
            return number == 1 ? query : query.Add(PageKey, number.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>The title of a page after the first says which it is.</summary>
        protected string Numbered(string title)
        {
            return Number == 1 ? title : Format("PublicTitleOfPage", title, Number);
        }

        public string SpecialtyOf(PublicDoctorSummaryDto doctor)
        {
            return SpecialtyWithTitle(doctor.Title, doctor.Specialty);
        }

        /// <summary>The places of all branches, each with its governorate.</summary>
        public IEnumerable<string> PlacesOf(PublicDoctorSummaryDto doctor)
        {
            return doctor.Places.Select(places => string.Join(L("PublicListSeparator"), places.Distinct())).Distinct();
        }

        public string StateOf(PublicDoctorSummaryDto doctor)
        {
            switch (doctor.BookingState)
            {
                case PublicBookingState.Open: return L("PublicCanBook");
                case PublicBookingState.UnderReview: return L("PublicCannotBookUnderReview");
                default: return L("PublicCannotBook");
            }
        }

        /// <summary>The list as schema.org data: only the links, as each page describes its own doctor.</summary>
        protected string ListData()
        {
            return Result.Doctors.Count == 0 ? null : ToJson(new Dictionary<string, object>
            {
                ["@context"] = "https://schema.org",
                ["@type"] = "ItemList",
                ["itemListElement"] = Result.Doctors.Select((d, i) => new Dictionary<string, object>
                {
                    ["@type"] = "ListItem",
                    ["position"] = i + 1,
                    ["url"] = Address(PublicSiteAddress.DoctorPath(Language, d.Slug))
                }).ToList()
            });
        }
    }
}

using Abp.Localization;
using Microsoft.AspNetCore.Mvc;
using Nabda.Doctors;
using Nabda.PublicPages;
using Nabda.PublicPages.Dto;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages
{
    /// <summary>The page of one doctor.</summary>
    public class DoctorModel : PublicPageModel
    {
        /// <summary>Search results cut a longer description.</summary>
        private const int MaxDescriptionLength = 160;

        // Arabic stays readable. The characters that could end a script element are still escaped.
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
        };

        private readonly IPublicDoctorAppService _doctors;

        public DoctorModel(
            ILocalizationManager localizationManager, PublicSiteAddress address, IPublicDoctorAppService doctors)
            : base(localizationManager, address)
        {
            _doctors = doctors;
        }

        public PublicDoctorDto Doctor { get; private set; }

        public override string Title => Place == null
            ? Format("PublicDoctorTitle", Doctor.Name, Specialty)
            : Format("PublicDoctorTitleWithPlace", Doctor.Name, Specialty, Place);

        public override string Description
        {
            get
            {
                var text = Title + ". " + (string.IsNullOrWhiteSpace(Doctor.Bio)
                    ? L("PublicDoctorDescription")
                    : string.Join(" ", Doctor.Bio.Split((char[])null, StringSplitOptions.RemoveEmptyEntries)));
                if (text.Length <= MaxDescriptionLength)
                {
                    return text;
                }

                var end = text.LastIndexOf(' ', MaxDescriptionLength - 1);
                return text.Substring(0, end > 0 ? end : MaxDescriptionLength - 1) + "…";
            }
        }

        public override string ShareImagePath => PhotoPath ?? base.ShareImagePath;

        public string PhotoPath => Doctor.PhotoId == null ? null : PublicSiteAddress.PhotoPath(Doctor.PhotoId.Value);

        /// <summary>With the title that the platform has approved.</summary>
        public string Specialty
        {
            get
            {
                switch (Doctor.Title)
                {
                    case DoctorTitle.Specialist: return Format("PublicTitleSpecialist", Doctor.Specialty);
                    case DoctorTitle.Consultant: return Format("PublicTitleConsultant", Doctor.Specialty);
                    default: return Doctor.Specialty;
                }
            }
        }

        public string BookingMessage
        {
            get
            {
                switch (Doctor.BookingState)
                {
                    case PublicBookingState.Open: return L("PublicBookByPhone");
                    case PublicBookingState.NotSubscribed: return L("PublicBookingNotSubscribed");
                    case PublicBookingState.UnderReview: return L("PublicBookingUnderReview");
                    default: return L("PublicBookingUnavailable");
                }
            }
        }

        /// <summary>The markaz of the first branch, which people search for.</summary>
        private string Place
        {
            get
            {
                var places = Doctor.Branches[0].Places;
                return places.Count > 1 ? places[places.Count - 2] : places.FirstOrDefault();
            }
        }

        public override string StructuredData
        {
            get
            {
                var data = new Dictionary<string, object>
                {
                    ["@context"] = "https://schema.org",
                    ["@type"] = "Physician",
                    ["name"] = Doctor.Name,
                    ["url"] = AddressIn(Language),
                    ["medicalSpecialty"] = Doctor.Specialty,
                    ["location"] = Doctor.Branches.Select(ToStructuredData).ToList()
                };
                if (PhotoPath != null)
                {
                    data["image"] = Address(PhotoPath);
                }

                return JsonSerializer.Serialize(data, JsonOptions);
            }
        }

        /// <summary>Never the address that was asked for, which can be spelled in other ways.</summary>
        public override string PathIn(string language)
        {
            return PublicSiteAddress.DoctorPath(language, Doctor.Slug);
        }

        public async Task<IActionResult> OnGetAsync(string slug)
        {
            Doctor = await _doctors.FindAsync(slug);
            if (Doctor == null)
            {
                return NotFound();
            }

            return Doctor.Slug == slug ? (IActionResult)Page() : RedirectPermanent(PathIn(Language));
        }

        /// <summary>The hours of a branch by day, in the order of the week.</summary>
        public IEnumerable<IGrouping<DayOfWeek, PublicHoursDto>> Days(PublicBranchDto branch)
        {
            return branch.Hours.GroupBy(h => h.Day);
        }

        public string DayName(DayOfWeek day)
        {
            return CultureInfo.CurrentCulture.DateTimeFormat.GetDayName(day);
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

        public string MapAddress(PublicBranchDto branch)
        {
            return branch.Latitude == null || branch.Longitude == null
                ? null
                : FormattableString.Invariant(
                    $"https://www.google.com/maps/search/?api=1&query={branch.Latitude},{branch.Longitude}");
        }

        private static Dictionary<string, object> ToStructuredData(PublicBranchDto branch)
        {
            var places = branch.Places;
            var data = new Dictionary<string, object>
            {
                ["@type"] = "MedicalClinic",
                ["name"] = branch.Name,
                ["address"] = new Dictionary<string, object>
                {
                    ["@type"] = "PostalAddress",
                    ["streetAddress"] = branch.Address,
                    ["addressLocality"] = places.FirstOrDefault(),
                    ["addressRegion"] = places.LastOrDefault(),
                    ["addressCountry"] = "EG"
                }
            };
            if (branch.Phone != null)
            {
                data["telephone"] = branch.Phone;
            }

            if (branch.Hours.Count > 0)
            {
                data["openingHoursSpecification"] = branch.Hours.Select(h => new Dictionary<string, object>
                {
                    ["@type"] = "OpeningHoursSpecification",
                    ["dayOfWeek"] = "https://schema.org/" + h.Day,
                    ["opens"] = h.From.ToString("HH:mm", CultureInfo.InvariantCulture),
                    ["closes"] = h.To.ToString("HH:mm", CultureInfo.InvariantCulture)
                }).ToList();
            }

            return data;
        }
    }
}

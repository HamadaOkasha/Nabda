using Abp.Localization;
using Abp.UI;
using Microsoft.AspNetCore.Mvc;
using Nabda.PublicPages;
using Nabda.PublicPages.Dto;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages
{
    /// <summary>A visitor tells the platform that something is wrong with a doctor's page.</summary>
    public class ReportModel : GuestPageModel
    {
        private readonly IPublicDoctorAppService _doctors;

        public ReportModel(
            ILocalizationManager localizationManager,
            PublicSiteAddress address,
            GuestCookies cookies,
            IPublicDoctorAppService doctors)
            : base(localizationManager, address, cookies)
        {
            _doctors = doctors;
        }

        [BindProperty]
        public PageReportReason? Reason { get; set; }

        [BindProperty]
        public string Details { get; set; }

        [BindProperty(SupportsGet = true)]
        public bool Sent { get; set; }

        public PublicDoctorDto Doctor { get; private set; }

        public PageReportReason[] Reasons { get; } =
        {
            PageReportReason.WrongDetails, PageReportReason.NotTheDoctor, PageReportReason.Offensive, PageReportReason.Other
        };

        public override string Title => Format("PublicReportTitle", Doctor.Name);

        public override string Description => Title;

        public override string PathIn(string language)
        {
            return PublicSiteAddress.ReportPath(language, Doctor.Slug);
        }

        public async Task<IActionResult> OnGetAsync(string slug)
        {
            Doctor = await _doctors.FindAsync(slug);
            return Doctor == null ? (IActionResult)NotFound() : Page();
        }

        public async Task<IActionResult> OnPostAsync(string slug)
        {
            Doctor = await _doctors.FindAsync(slug);
            if (Doctor == null)
            {
                return NotFound();
            }

            Details = Details?.Trim().Replace("\r\n", "\n"); // A browser counts a new line as one character
            if (Reason == null)
            {
                FieldErrors[nameof(Reason)] = L("PublicRequiredField");
            }
            else if (Reason == PageReportReason.Other)
            {
                Require(nameof(Details), Details);
            }

            if (Details?.Length > PageReport.MaxDetailsLength)
            {
                FieldErrors[nameof(Details)] = Format("PublicTooLong", PageReport.MaxDetailsLength);
            }

            if (FieldErrors.Count > 0)
            {
                return Page();
            }

            try
            {
                if (!await _doctors.ReportAsync(Doctor.Slug, Reason.Value, Details))
                {
                    return NotFound();
                }
            }
            catch (UserFriendlyException exception)
            {
                Error = exception.Message;
                return Page();
            }

            return Redirect(PathIn(Language) + "?sent=true");
        }
    }
}

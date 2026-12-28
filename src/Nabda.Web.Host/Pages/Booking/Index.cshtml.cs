using Abp.Domain.Uow;
using Abp.Localization;
using Abp.UI;
using Microsoft.AspNetCore.Mvc;
using Nabda.PublicPages;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages.Booking
{
    /// <summary>Finds an appointment by its number and phone. The code of the phone opens it.</summary>
    [UnitOfWork(IsDisabled = true)]
    public class IndexModel : GuestPageModel
    {
        private readonly IGuestAppointmentAppService _appointments;

        public IndexModel(
            ILocalizationManager localizationManager,
            PublicSiteAddress address,
            GuestCookies cookies,
            IGuestAppointmentAppService appointments)
            : base(localizationManager, address, cookies)
        {
            _appointments = appointments;
        }

        [BindProperty]
        public string Number { get; set; }

        [BindProperty]
        public string Phone { get; set; }

        public override string Title => L("PublicTrackTitle");

        public void OnGet()
        {
        }

        public async Task<IActionResult> OnPostAsync()
        {
            Require(nameof(Number), Number);
            Require(nameof(Phone), Phone);
            if (FieldErrors.Count > 0)
            {
                return Page();
            }

            try
            {
                var code = await _appointments.SendCodeAsync(Number, Phone);
                Cookies.Write(HttpContext, AppointmentAccess.Cookie, new AppointmentAccess
                {
                    Number = Number.Trim(),
                    Phone = Phone,
                    Reference = code.Reference,
                    CanSendBySms = code.CanSendBySms
                }, AppointmentAccess.Lifetime);
            }
            catch (UserFriendlyException exception)
            {
                Error = exception.Message;
                return Page();
            }

            return Redirect($"/{Language}/booking/code");
        }
    }
}

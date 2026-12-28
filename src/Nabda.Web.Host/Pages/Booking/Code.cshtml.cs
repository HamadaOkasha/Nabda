using Abp.Domain.Uow;
using Abp.Localization;
using Abp.UI;
using Microsoft.AspNetCore.Mvc;
using Nabda.PublicPages;
using Nabda.PublicPages.Dto;
using System;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages.Booking
{
    /// <summary>The code of the phone, before anything about the appointment is shown.</summary>
    [UnitOfWork(IsDisabled = true)]
    public class CodeModel : CodePageModel
    {
        private readonly IGuestAppointmentAppService _appointments;
        private AppointmentAccess _access;

        public CodeModel(
            ILocalizationManager localizationManager,
            PublicSiteAddress address,
            GuestCookies cookies,
            IGuestAppointmentAppService appointments)
            : base(localizationManager, address, cookies)
        {
            _appointments = appointments;
        }

        [BindProperty]
        public string Code { get; set; }

        public override string Phone => _access.Phone;

        public override bool CanSendBySms => _access.CanSendBySms;

        public override string SubmitText => L("PublicContinue");

        public IActionResult OnGet()
        {
            return Load() ?? Page();
        }

        public async Task<IActionResult> OnPostAsync()
        {
            var elsewhere = Load();
            if (elsewhere != null)
            {
                return elsewhere;
            }

            Require(nameof(Code), Code);
            if (FieldErrors.Count > 0)
            {
                return Page();
            }

            if (!await _appointments.VerifyAsync(_access.Reference, _access.Phone, Code))
            {
                FieldErrors[nameof(Code)] = L("PublicCodeWrong");
                return Page();
            }

            _access.IsVerified = true;
            Save();

            return Redirect($"/{Language}/booking/details");
        }

        public Task<IActionResult> OnPostAgainAsync()
        {
            return SendAsync(() => _appointments.SendCodeAsync(_access.Number, _access.Phone, Guid.Empty, true));
        }

        public Task<IActionResult> OnPostSmsAsync()
        {
            return SendAsync(() => _appointments.SendBySmsAsync(_access.Reference, _access.Phone));
        }

        private async Task<IActionResult> SendAsync(Func<Task<GuestCodeDto>> send)
        {
            var elsewhere = Load();
            if (elsewhere != null)
            {
                return elsewhere;
            }

            try
            {
                var code = await send();
                _access.Reference = code.Reference;
                _access.CanSendBySms = code.CanSendBySms;
                Save();
                Notice = L("PublicCodeSentAgain");
            }
            catch (UserFriendlyException exception)
            {
                Error = exception.Message;
            }

            return Page();
        }

        /// <returns>Where to go instead, or null to stay.</returns>
        private IActionResult Load()
        {
            _access = Cookies.Read<AppointmentAccess>(HttpContext, AppointmentAccess.Cookie);
            if (_access == null)
            {
                return Redirect(PublicSiteAddress.TrackingPath(Language));
            }

            return _access.IsVerified ? Redirect($"/{Language}/booking/details") : null;
        }

        private void Save()
        {
            Cookies.Write(HttpContext, AppointmentAccess.Cookie, _access, AppointmentAccess.Lifetime);
        }
    }
}

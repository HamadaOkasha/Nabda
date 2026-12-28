using Abp.Domain.Uow;
using Abp.Localization;
using Abp.UI;
using Microsoft.AspNetCore.Mvc;
using Nabda.PublicPages;
using Nabda.PublicPages.Dto;
using System;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages.Account
{
    /// <summary>The code of the phone, before anything about its account is shown.</summary>
    [UnitOfWork(IsDisabled = true)]
    public class CodeModel : CodePageModel
    {
        private readonly IPatientAccountAppService _accounts;
        private AccountCode _code;

        public CodeModel(
            ILocalizationManager localizationManager,
            PublicSiteAddress address,
            GuestCookies cookies,
            IPatientAccountAppService accounts)
            : base(localizationManager, address, cookies)
        {
            _accounts = accounts;
        }

        [BindProperty]
        public string Code { get; set; }

        public override string Phone => _code.Phone;

        public override bool CanSendBySms => _code.CanSendBySms;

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

            _code.Proof = await _accounts.VerifyAsync(_code.Reference, _code.Phone, Code);
            if (_code.Proof == null)
            {
                FieldErrors[nameof(Code)] = L("PublicCodeWrong");
                return Page();
            }

            Save();

            return Redirect(PublicSiteAddress.AccountPath(Language) + "/password");
        }

        public Task<IActionResult> OnPostAgainAsync()
        {
            return SendAsync(() => _accounts.SendCodeAsync(_code.Phone, Guid.Empty, true));
        }

        public Task<IActionResult> OnPostSmsAsync()
        {
            return SendAsync(() => _accounts.SendBySmsAsync(_code.Reference, _code.Phone));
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
                _code.Reference = code.Reference;
                _code.CanSendBySms = code.CanSendBySms;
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
            _code = Cookies.Read<AccountCode>(HttpContext, AccountCode.Cookie);
            if (_code == null)
            {
                return Redirect(PublicSiteAddress.AccountPath(Language) + "/start");
            }

            return _code.Proof != null ? Redirect(PublicSiteAddress.AccountPath(Language) + "/password") : null;
        }

        private void Save()
        {
            Cookies.Write(HttpContext, AccountCode.Cookie, _code, AccountCode.Lifetime);
        }
    }
}

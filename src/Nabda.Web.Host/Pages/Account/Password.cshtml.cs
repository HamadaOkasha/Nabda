using Abp.Domain.Uow;
using Abp.Localization;
using Abp.UI;
using Microsoft.AspNetCore.Mvc;
using Nabda.Patients;
using Nabda.PublicPages;
using Nabda.PublicPages.Dto;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages.Account
{
    /// <summary>After the code: the name and password of a new account, or only the password if there is one.</summary>
    [UnitOfWork(IsDisabled = true)]
    public class PasswordModel : AccountPageModel
    {
        private AccountCode _code;

        public PasswordModel(
            ILocalizationManager localizationManager,
            PublicSiteAddress address,
            GuestCookies cookies,
            IPatientAccountAppService accounts)
            : base(localizationManager, address, cookies, accounts)
        {
        }

        [BindProperty]
        public string FullName { get; set; }

        [BindProperty]
        public string Password { get; set; }

        /// <summary>The version of the text that was shown next to the box, if it was ticked.</summary>
        [BindProperty]
        public string Consent { get; set; }

        [BindProperty]
        public bool Remember { get; set; }

        public bool IsNew { get; private set; }

        /// <summary>For password managers.</summary>
        public string Phone => LocalPhone(_code.Phone);

        public string ConsentVersion => ConsentText.CurrentVersion;

        public string ConsentWords => ConsentText.Text;

        public override string Title => L(IsNew ? "PublicAccountNew" : "PublicAccountNewPassword");

        public async Task<IActionResult> OnGetAsync()
        {
            return await LoadCodeAsync() ?? Page();
        }

        public async Task<IActionResult> OnPostAsync()
        {
            var elsewhere = await LoadCodeAsync();
            if (elsewhere != null)
            {
                return elsewhere;
            }

            Require(nameof(Password), Password);
            if (IsNew)
            {
                Require(nameof(FullName), FullName);
                if (Consent != ConsentVersion)
                {
                    FieldErrors[nameof(Consent)] = L("PatientConsentRequired");
                }
            }

            if (FieldErrors.Count > 0)
            {
                return Page();
            }

            try
            {
                var account = IsNew ? await RegisterAsync() : await ChangeAsync();
                if (account != null)
                {
                    return SignIn(account, Remember);
                }

                Error = L("PasswordResetExpired");
            }
            catch (UserFriendlyException exception)
            {
                Error = exception.Message;
            }

            return Page();
        }

        private Task<PatientAccountDto> RegisterAsync()
        {
            return Accounts.RegisterAsync(new RegisterPatientDto
            {
                Proof = _code.Proof, FullName = FullName, Password = Password, ConsentVersion = Consent
            });
        }

        private async Task<PatientAccountDto> ChangeAsync()
        {
            return await Accounts.SetPasswordAsync(_code.Proof, Password)
                ? await Accounts.FindByPhoneAsync(_code.Phone)
                : null;
        }

        /// <returns>Where to go instead, or null to stay.</returns>
        private async Task<IActionResult> LoadCodeAsync()
        {
            _code = Cookies.Read<AccountCode>(HttpContext, AccountCode.Cookie);
            if (_code?.Proof == null)
            {
                // The form was sent twice, and the first request has signed them in
                return await LoadAsync() == null ? Redirect(HomePath) : Redirect(HomePath + "/start");
            }

            var state = await Accounts.GetStateAsync(_code.Phone);
            IsNew = state == PatientAccountState.None;
            if (state == PatientAccountState.Stopped)
            {
                Cookies.Delete(HttpContext, AccountCode.Cookie);
                return Redirect(HomePath + "/stopped");
            }

            return null;
        }
    }
}

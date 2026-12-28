using Abp.Domain.Uow;
using Abp.Localization;
using Microsoft.AspNetCore.Mvc;
using Nabda.Authentication;
using Nabda.Authorization.Login;
using Nabda.PublicPages;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages.Account
{
    /// <summary>The phone and password of a patient who has an account.</summary>
    [UnitOfWork(IsDisabled = true)] // A failure that is counted must stay counted
    public class LoginModel : AccountPageModel
    {
        private readonly LoginAttempts _attempts;

        public LoginModel(
            ILocalizationManager localizationManager,
            PublicSiteAddress address,
            GuestCookies cookies,
            IPatientAccountAppService accounts,
            LoginAttempts attempts)
            : base(localizationManager, address, cookies, accounts)
        {
            _attempts = attempts;
        }

        [BindProperty]
        public string Phone { get; set; }

        [BindProperty]
        public string Password { get; set; }

        [BindProperty]
        public bool Remember { get; set; }

        public override string Title => L("PublicAccountLogin");

        public async Task<IActionResult> OnGetAsync()
        {
            return await LoadAsync() == null ? Redirect(HomePath) : (IActionResult)Page();
        }

        public async Task<IActionResult> OnPostAsync()
        {
            Require(nameof(Phone), Phone);
            Require(nameof(Password), Password);
            if (FieldErrors.Count > 0)
            {
                return Page();
            }

            var device = new LoginDevice(Cookies.Read<AccountDevice>(HttpContext, AccountDevice.Cookie)?.Token);
            var user = (await _attempts.VerifyPatientAsync(Phone, Password, device))?.User;
            // With the stamp of the password that was checked: null if it was changed since
            var account = user == null ? null : await Accounts.FindSignedInAsync(user.Id, SecretToken.Hash(user.SecurityStamp));
            if (account == null)
            {
                Error = L("LoginFailedOrLocked");
                return Page();
            }

            Cookies.Write(HttpContext, AccountDevice.Cookie, new AccountDevice { Token = device.Issued }, KnownDeviceManager.Lifetime);

            return SignIn(account, Remember);
        }
    }
}

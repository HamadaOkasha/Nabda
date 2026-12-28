using Abp.Domain.Uow;
using Abp.Localization;
using Abp.UI;
using Microsoft.AspNetCore.Mvc;
using Nabda.PublicPages;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages.Account
{
    /// <summary>The name and password of the account, and signing out.</summary>
    [UnitOfWork(IsDisabled = true)]
    public class ProfileModel : AccountPageModel
    {
        public ProfileModel(
            ILocalizationManager localizationManager,
            PublicSiteAddress address,
            GuestCookies cookies,
            IPatientAccountAppService accounts)
            : base(localizationManager, address, cookies, accounts)
        {
        }

        [BindProperty]
        public string FullName { get; set; }

        [BindProperty(SupportsGet = true)]
        public bool Saved { get; set; }

        public override string Title => L("PublicProfile");

        public async Task<IActionResult> OnGetAsync()
        {
            var elsewhere = await LoadAsync();
            FullName = Account?.FullName;

            return elsewhere ?? Page();
        }

        public async Task<IActionResult> OnPostAsync()
        {
            var elsewhere = await LoadAsync();
            if (elsewhere != null)
            {
                return elsewhere;
            }

            Saved = false;
            Require(nameof(FullName), FullName);
            if (FieldErrors.Count > 0)
            {
                return Page();
            }

            try
            {
                await Accounts.RenameAsync(Account, FullName);
            }
            catch (UserFriendlyException exception)
            {
                FieldErrors[nameof(FullName)] = exception.Message;
                return Page();
            }

            return Redirect(HomePath + "/profile?saved=true");
        }

        /// <summary>Also of an open booking and a proven code: the next person at this device must not get them.</summary>
        public IActionResult OnPostLogout()
        {
            Cookies.Delete(HttpContext, AccountSession.Cookie);
            Cookies.Delete(HttpContext, AccountCode.Cookie);
            Cookies.Delete(HttpContext, AppointmentAccess.Cookie);
            Cookies.Delete(HttpContext, PendingBooking.Cookie);

            return Redirect($"/{Language}");
        }
    }
}

using Abp.Localization;
using Microsoft.AspNetCore.Mvc;
using Nabda.PublicPages;
using Nabda.PublicPages.Dto;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages.Account
{
    /// <summary>A page about the account of a patient.</summary>
    public abstract class AccountPageModel : GuestPageModel
    {
        protected AccountPageModel(
            ILocalizationManager localizationManager,
            PublicSiteAddress address,
            GuestCookies cookies,
            IPatientAccountAppService accounts)
            : base(localizationManager, address, cookies)
        {
            Accounts = accounts;
        }

        public override string Description => L("PublicAccountDescription");

        protected IPatientAccountAppService Accounts { get; }

        /// <summary>Who is signed in. Null on the pages before that.</summary>
        public PatientAccountDto Account { get; private set; }

        protected string HomePath => PublicSiteAddress.AccountPath(Language);

        /// <returns>Where to go instead, or null if they are signed in.</returns>
        protected async Task<IActionResult> LoadAsync()
        {
            var session = Cookies.Read<AccountSession>(HttpContext, AccountSession.Cookie);
            Account = session == null ? null : await Accounts.FindSignedInAsync(session.UserId, session.StampHash);

            return Account == null ? Redirect(HomePath + "/login") : null;
        }

        protected IActionResult SignIn(PatientAccountDto account, bool remember)
        {
            Cookies.Write(HttpContext, AccountSession.Cookie,
                new AccountSession { UserId = account.UserId, StampHash = account.StampHash },
                remember ? AccountSession.LongLifetime : AccountSession.Lifetime);
            Cookies.Delete(HttpContext, AccountCode.Cookie);

            return Redirect(HomePath);
        }
    }
}

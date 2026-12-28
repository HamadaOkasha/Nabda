using Abp.Localization;
using Microsoft.AspNetCore.Mvc;
using Nabda.PublicPages;
using Nabda.PublicPages.Dto;
using System.Globalization;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages.Account
{
    /// <summary>A page about the account of a patient.</summary>
    public abstract class AccountPageModel : GuestPageModel
    {
        private const int MaxPage = 1000;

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

        /// <summary>Shows one of their bookings. The number goes into the encrypted cookie, not into the address.</summary>
        /// <param name="otherwise">Where to go if it is not theirs.</param>
        protected async Task<IActionResult> OpenBookingAsync(string number, string otherwise)
        {
            if (string.IsNullOrWhiteSpace(number) || !await Accounts.OwnsAsync(Account, number))
            {
                return Redirect(otherwise);
            }

            Cookies.Write(HttpContext, AppointmentAccess.Cookie, new AppointmentAccess
            {
                Number = number.Trim(), Phone = Account.Phone, IsVerified = true, AccountId = Account.UserId
            }, AppointmentAccess.Lifetime);

            return Redirect($"/{Language}/booking/details");
        }

        /// <summary>The page that the address asks for, from 1.</summary>
        protected int ReadPage(string key)
        {
            return int.TryParse(Request.Query[key], NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                   && number >= 1 && number <= MaxPage ? number : 1;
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

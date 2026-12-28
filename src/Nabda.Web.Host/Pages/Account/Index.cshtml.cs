using Abp.Domain.Uow;
using Abp.Localization;
using Microsoft.AspNetCore.Mvc;
using Nabda.Bookings;
using Nabda.Patients;
using Nabda.PublicPages;
using Nabda.PublicPages.Dto;
using System;
using System.Globalization;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages.Account
{
    /// <summary>What a patient has booked, in every clinic.</summary>
    [UnitOfWork(IsDisabled = true)]
    public class IndexModel : AccountPageModel
    {
        private const string UpcomingKey = "u";
        private const string PreviousKey = "p";
        private const int MaxPage = 1000;

        public IndexModel(
            ILocalizationManager localizationManager,
            PublicSiteAddress address,
            GuestCookies cookies,
            IPatientAccountAppService accounts)
            : base(localizationManager, address, cookies, accounts)
        {
        }

        [BindProperty]
        public string Number { get; set; }

        public override string Title => L("PublicMyAccount");

        public AccountBookingsDto Upcoming { get; private set; }

        public AccountBookingsDto Previous { get; private set; }

        public async Task<IActionResult> OnGetAsync()
        {
            return await LoadAsync() ?? await ShowAsync();
        }

        /// <summary>The number goes into the encrypted cookie, not into the address.</summary>
        public async Task<IActionResult> OnPostOpenAsync()
        {
            var elsewhere = await LoadAsync();
            if (elsewhere != null)
            {
                return elsewhere;
            }

            if (!await Accounts.OwnsAsync(Account, Number))
            {
                return Redirect(HomePath);
            }

            Open();

            return Redirect($"/{Language}/booking/details");
        }

        /// <summary>One that they booked for someone else with this phone, or under another name.</summary>
        public async Task<IActionResult> OnPostAddAsync()
        {
            var elsewhere = await LoadAsync();
            if (elsewhere != null)
            {
                return elsewhere;
            }

            Require(nameof(Number), Number);
            if (FieldErrors.Count == 0 && !await Accounts.LinkAsync(Account, Number))
            {
                FieldErrors[nameof(Number)] = L("PublicAccountBookingNotFound");
            }

            if (FieldErrors.Count > 0)
            {
                return await ShowAsync();
            }

            return Redirect(HomePath);
        }

        /// <summary>Turns one of the two lists, and leaves the other where it is.</summary>
        public string PathOfPage(AccountBookingsDto list, int number)
        {
            var upcoming = list == Upcoming ? number : Upcoming.Page;
            var previous = list == Previous ? number : Previous.Page;

            return HomePath + FormattableString.Invariant($"?{UpcomingKey}={upcoming}&{PreviousKey}={previous}");
        }

        /// <returns>Null if there is nothing to say.</returns>
        public string PaymentText(AccountBooking booking)
        {
            if (booking.OwesRefund)
            {
                return L("PublicRefundDue");
            }

            // Written out, so that the test of the texts sees each key
            switch (booking.PaymentStatus)
            {
                case AppointmentPaymentStatus.PendingVerification: return L("PublicPayment_PendingVerification");
                case AppointmentPaymentStatus.PartiallyPaid: return L("PublicPayment_PartiallyPaid");
                case AppointmentPaymentStatus.Paid: return L("PublicPayment_Paid");
                case AppointmentPaymentStatus.PartiallyRefunded: return L("PublicPayment_PartiallyRefunded");
                case AppointmentPaymentStatus.Refunded: return L("PublicPayment_Refunded");
                default: return null;
            }
        }

        private void Open()
        {
            Cookies.Write(HttpContext, AppointmentAccess.Cookie, new AppointmentAccess
            {
                Number = Number.Trim(), Phone = Account.Phone, IsVerified = true, AccountId = Account.UserId
            }, AppointmentAccess.Lifetime);
        }

        private async Task<IActionResult> ShowAsync()
        {
            Upcoming = await Accounts.GetBookingsAsync(Account, true, ReadPage(UpcomingKey));
            Previous = await Accounts.GetBookingsAsync(Account, false, ReadPage(PreviousKey));

            return Page();
        }

        private int ReadPage(string key)
        {
            return int.TryParse(Request.Query[key], NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                   && number >= 1 && number <= MaxPage ? number : 1;
        }
    }
}

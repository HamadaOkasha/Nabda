using Abp.Domain.Uow;
using Abp.Localization;
using Abp.UI;
using Microsoft.AspNetCore.Mvc;
using Nabda.PublicPages;
using Nabda.PublicPages.Dto;
using Nabda.Timing;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages.Book
{
    /// <summary>After the code, for a time with a deposit: the receipt of the transfer books it.</summary>
    [UnitOfWork(IsDisabled = true)]
    [RequestSizeLimit(ReceiptForm.MaxRequestBytes)]
    public class PayModel : GuestPageModel
    {
        private readonly IGuestBookingAppService _bookings;
        private List<GuestPaymentAccountDto> _accounts;

        public PayModel(
            ILocalizationManager localizationManager,
            PublicSiteAddress address,
            GuestCookies cookies,
            IGuestBookingAppService bookings)
            : base(localizationManager, address, cookies)
        {
            _bookings = bookings;
        }

        [BindProperty]
        public ReceiptForm Receipt { get; set; } = new ReceiptForm();

        public PendingBooking Pending { get; private set; }

        /// <summary>The doctor has stopped taking bookings, maybe after the patient made the transfer.</summary>
        public bool IsClosed { get; private set; }

        public override string Title => L("PublicPayTitle");

        /// <summary>In Egypt.</summary>
        public string Until => Time(TimeOnly.FromDateTime(EgyptTime.ToLocal(Pending.ExpiresAt)));

        public ReceiptFormView ReceiptView => new ReceiptFormView { Page = this, Form = Receipt, Accounts = _accounts };

        public async Task<IActionResult> OnGetAsync()
        {
            var elsewhere = await LoadAsync();
            if (elsewhere != null)
            {
                return elsewhere;
            }

            Receipt.Amount = Pending.DepositDue.ToString("0.##", CultureInfo.InvariantCulture);

            return Page();
        }

        public async Task<IActionResult> OnPostAsync()
        {
            var elsewhere = await LoadAsync();
            if (elsewhere != null)
            {
                return elsewhere;
            }

            var receipt = Read(Receipt);
            if (receipt == null)
            {
                return Page();
            }

            using (receipt.File)
            {
                try
                {
                    var number = await _bookings.PayAsync(new ConfirmTimeDto
                    {
                        Slug = Pending.Slug,
                        PublicId = Pending.PublicId,
                        Token = Pending.Token,
                        Key = Pending.Key,
                        FullName = Pending.FullName,
                        ConsentVersion = Pending.ConsentVersion
                    }, receipt);

                    return Booked(number, Pending.Phone);
                }
                catch (UserFriendlyException exception)
                {
                    Error = exception.Message;
                    return Page();
                }
            }
        }

        /// <returns>Where to go instead, or null if a receipt is awaited.</returns>
        private async Task<IActionResult> LoadAsync()
        {
            Pending = Cookies.Read<PendingBooking>(HttpContext, PendingBooking.Cookie);
            if (Pending == null)
            {
                return Expired();
            }

            // The form was sent twice, and the first request has booked
            var number = await _bookings.FindConfirmedAsync(Pending.Slug, Pending.PublicId, Pending.Token);
            if (number != null)
            {
                return Booked(number, Pending.Phone);
            }

            try
            {
                if (await _bookings.FindPaymentDeadlineAsync(Pending.Slug, Pending.PublicId, Pending.Token) == null)
                {
                    return Redirect($"/{Language}/book/code");
                }

                _accounts = await _bookings.GetPaymentAccountsAsync(Pending.Slug);
            }
            catch (UserFriendlyException exception)
            {
                (IsClosed, Error) = (true, exception.Message);
                return Page();
            }

            return null;
        }
    }
}

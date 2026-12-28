using Abp.Domain.Uow;
using Abp.Localization;
using Abp.UI;
using Microsoft.AspNetCore.Mvc;
using Nabda.Bookings;
using Nabda.PublicPages;
using Nabda.PublicPages.Dto;
using System;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages.Book
{
    /// <summary>The last step: the code of the phone turns the kept time into an appointment.</summary>
    [UnitOfWork(IsDisabled = true)]
    public class CodeModel : CodePageModel
    {
        private const int ChecksForOtherRequest = 30;

        private static readonly TimeSpan CheckInterval = TimeSpan.FromMilliseconds(300);

        private readonly IGuestBookingAppService _bookings;

        public CodeModel(
            ILocalizationManager localizationManager,
            PublicSiteAddress address,
            GuestCookies cookies,
            IGuestBookingAppService bookings)
            : base(localizationManager, address, cookies)
        {
            _bookings = bookings;
        }

        [BindProperty]
        public string Code { get; set; }

        public PendingBooking Pending { get; private set; }

        public override string Phone => Pending.Phone;

        public override bool CanSendBySms => Pending.CanSendBySms;

        public override string SubmitText => L("PublicConfirmBooking");

        public override bool NeedsCode => Pending.Proof == null;

        public string When => Pending.Time == null ? Day(Pending.Date) : Day(Pending.Date) + L("PublicListSeparator") + Time(Pending.Time.Value);

        /// <summary>Back to the form, for a wrong phone or name.</summary>
        public string DetailsPath => FormattableString.Invariant(
            $"/{Language}/book/details/{Pending.Slug}?branch={Pending.BranchId}&service={Pending.ServiceId}&slot={Uri.EscapeDataString(Pending.Slot)}");

        public IActionResult OnGet()
        {
            return Load() ? (IActionResult)Page() : Expired();
        }

        public async Task<IActionResult> OnPostAsync()
        {
            if (!Load())
            {
                return Expired();
            }

            // The form was sent twice, and the first request has booked
            var next = await FindNextAsync();
            if (next != null)
            {
                return next;
            }

            if (NeedsCode)
            {
                Require(nameof(Code), Code);
                if (FieldErrors.Count > 0)
                {
                    return Page();
                }

                Pending.Proof = await _bookings.VerifyAsync(Pending.Reference, Pending.Phone, Code);
                if (Pending.Proof == null)
                {
                    // Only a code that was right is worth waiting for
                    var isUsed = await _bookings.IsCodeUsedAsync(Pending.Reference);
                    next = isUsed ? await WaitForOtherRequestAsync() : null;
                    if (next != null)
                    {
                        return next;
                    }

                    FieldErrors[nameof(Code)] = L(isUsed ? "PublicCodeUsed" : "PublicCodeWrong");
                    return Page();
                }
            }

            try
            {
                if (Pending.DepositDue > 0)
                {
                    return ToPayment(await _bookings.StartPaymentAsync(
                        Pending.Slug, Pending.PublicId, Pending.Token, Pending.Proof));
                }

                return Booked(await _bookings.ConfirmAsync(new ConfirmTimeDto
                {
                    Slug = Pending.Slug,
                    PublicId = Pending.PublicId,
                    Token = Pending.Token,
                    Key = Pending.Key,
                    Proof = Pending.Proof,
                    FullName = Pending.FullName,
                    ConsentVersion = Pending.ConsentVersion
                }));
            }
            catch (UserFriendlyException exception)
            {
                Error = exception.Message;
                if ((exception as BookingRefusedException)?.Refusal == BookingRefusal.PhoneNotVerified)
                {
                    Pending.Proof = null; // Too old: a new code is needed
                }

                Save(); // With the proof, because the code works only once
                return Page();
            }
        }

        public Task<IActionResult> OnPostAgainAsync()
        {
            return SendAsync(() => _bookings.SendAgainAsync(Pending.Slug, Pending.PublicId, Pending.Phone));
        }

        public Task<IActionResult> OnPostSmsAsync()
        {
            return SendAsync(() => _bookings.SendBySmsAsync(Pending.Slug, Pending.Reference, Pending.Phone));
        }

        /// <summary>Gives the time back and shows the others.</summary>
        public async Task<IActionResult> OnPostOtherAsync()
        {
            if (!Load())
            {
                return Expired();
            }

            await _bookings.ReleaseAsync(Pending.Slug, Pending.PublicId, Pending.Token);
            Cookies.Delete(HttpContext, PendingBooking.Cookie);

            return Redirect(FormattableString.Invariant(
                $"{PublicSiteAddress.BookPath(Language, Pending.Slug)}?branch={Pending.BranchId}&service={Pending.ServiceId}"));
        }

        private async Task<IActionResult> SendAsync(Func<Task<GuestCodeDto>> send)
        {
            if (!Load())
            {
                return Expired();
            }

            try
            {
                var code = await send();
                Pending.Reference = code.Reference;
                Pending.CanSendBySms = code.CanSendBySms;
                Save();
                Notice = L("PublicCodeSentAgain");
            }
            catch (UserFriendlyException exception)
            {
                Error = exception.Message;
            }

            return Page();
        }

        /// <returns>The appointment or the payment, if the code has already led there, and otherwise null.</returns>
        private async Task<IActionResult> FindNextAsync()
        {
            var number = await _bookings.FindConfirmedAsync(Pending.Slug, Pending.PublicId, Pending.Token);
            if (number != null)
            {
                return Booked(number);
            }

            var deadline = Pending.DepositDue == 0
                ? null
                : await _bookings.FindPaymentDeadlineAsync(Pending.Slug, Pending.PublicId, Pending.Token);

            return deadline == null ? null : ToPayment(deadline.Value);
        }

        /// <summary>After a double click the first request uses the code, and may still be booking.</summary>
        private async Task<IActionResult> WaitForOtherRequestAsync()
        {
            for (var i = 0; i < ChecksForOtherRequest; i++)
            {
                var next = await FindNextAsync();
                if (next != null)
                {
                    return next;
                }

                await Task.Delay(CheckInterval);
            }

            return null;
        }

        private IActionResult ToPayment(DateTime deadline)
        {
            Pending.ExpiresAt = deadline;
            Save();

            return Redirect($"/{Language}/book/pay");
        }

        private bool Load()
        {
            Pending = Cookies.Read<PendingBooking>(HttpContext, PendingBooking.Cookie);
            return Pending != null;
        }

        private void Save()
        {
            Save(Pending);
        }

        private IActionResult Booked(string number)
        {
            return Booked(number, Pending.Phone);
        }
    }
}

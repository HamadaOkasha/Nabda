using Abp.Domain.Uow;
using Abp.Localization;
using Abp.Timing;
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
        private const int ChecksForOtherRequest = 5;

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
            var number = await FindConfirmedAsync();
            if (number != null)
            {
                return Booked(number);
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
                    number = await WaitForOtherRequestAsync();
                    if (number != null)
                    {
                        return Booked(number);
                    }

                    FieldErrors[nameof(Code)] = L("PublicCodeWrong");
                    return Page();
                }
            }

            try
            {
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

        private Task<string> FindConfirmedAsync()
        {
            return _bookings.FindConfirmedAsync(Pending.Slug, Pending.PublicId, Pending.Token);
        }

        /// <summary>After a double click the first request uses the code, and may still be booking.</summary>
        private async Task<string> WaitForOtherRequestAsync()
        {
            for (var i = 0; i < ChecksForOtherRequest; i++)
            {
                var number = await FindConfirmedAsync();
                if (number != null)
                {
                    return number;
                }

                await Task.Delay(CheckInterval);
            }

            return null;
        }

        private bool Load()
        {
            Pending = Cookies.Read<PendingBooking>(HttpContext, PendingBooking.Cookie);
            return Pending != null;
        }

        /// <summary>The time is kept no longer because the cookie was written again.</summary>
        private void Save()
        {
            var left = Pending.ExpiresAt - Clock.Now;
            if (left > TimeSpan.Zero)
            {
                Cookies.Write(HttpContext, PendingBooking.Cookie, Pending, left);
            }
        }

        private IActionResult Booked(string number)
        {
            Cookies.Delete(HttpContext, PendingBooking.Cookie);
            Cookies.Write(HttpContext, AppointmentAccess.Cookie,
                new AppointmentAccess { Number = number, Phone = Pending.Phone, IsVerified = true }, AppointmentAccess.Lifetime);

            return Redirect($"/{Language}/booking/details");
        }

        /// <summary>There is no page to go back to: the cookie had its address. It is also gone once it is booked.</summary>
        private IActionResult Expired()
        {
            var access = Cookies.Read<AppointmentAccess>(HttpContext, AppointmentAccess.Cookie);

            return Redirect(access?.IsVerified == true
                ? $"/{Language}/booking/details"
                : PublicSiteAddress.TrackingPath(Language));
        }
    }
}

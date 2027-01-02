using Abp.Localization;
using Abp.Timing;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Nabda.Bookings;
using Nabda.PublicPages;
using Nabda.PublicPages.Dto;
using Nabda.Validation;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Nabda.Web.Host.Pages
{
    /// <summary>
    /// A page for booking or for one appointment. Search engines leave it out, and no cache keeps it. It has no unit of
    /// work: a booking opens its own transaction, and a code is never sent inside one.
    /// </summary>
    public abstract class GuestPageModel : PublicPageModel
    {
        protected GuestPageModel(ILocalizationManager localizationManager, PublicSiteAddress address, GuestCookies cookies)
            : base(localizationManager, address)
        {
            Cookies = cookies;
        }

        protected GuestCookies Cookies { get; }

        public override string Description => L("PublicTrackDescription");

        public override bool IsIndexable => false;

        /// <summary>What is wrong with the request as a whole. Null for nothing.</summary>
        public string Error { get; protected set; }

        /// <summary>What is wrong with a field, by its name.</summary>
        public IDictionary<string, string> FieldErrors { get; } = new Dictionary<string, string>();

        public override void OnPageHandlerExecuting(PageHandlerExecutingContext context)
        {
            Response.Headers["Cache-Control"] = "no-store";
        }

        public string FieldError(string name)
        {
            return FieldErrors.TryGetValue(name, out var error) ? error : null;
        }

        /// <summary>The time is kept no longer because the cookie was written again.</summary>
        protected void Save(PendingBooking pending)
        {
            var left = pending.ExpiresAt - Clock.Now;
            if (left > TimeSpan.Zero)
            {
                Cookies.Write(HttpContext, PendingBooking.Cookie, pending, left);
            }
        }

        /// <summary>The visitor has proven the phone, so they see the appointment without another code.</summary>
        protected IActionResult Booked(string number, string phone)
        {
            Cookies.Delete(HttpContext, PendingBooking.Cookie);
            Cookies.Write(HttpContext, AppointmentAccess.Cookie,
                new AppointmentAccess { Number = number, Phone = phone, IsVerified = true }, AppointmentAccess.Lifetime);

            return Redirect($"/{Language}/booking/details");
        }

        /// <summary>There is no page to go back to: the cookie had its address. It is also gone once it is booked.</summary>
        protected IActionResult Expired()
        {
            var access = Cookies.Read<AppointmentAccess>(HttpContext, AppointmentAccess.Cookie);

            return Redirect(access?.IsVerified == true
                ? $"/{Language}/booking/details"
                : PublicSiteAddress.TrackingPath(Language));
        }

        /// <summary>Checks the form of a transfer. What is wrong is in <see cref="FieldErrors"/>.</summary>
        /// <returns>Null if something is wrong. The caller disposes the file.</returns>
        protected GuestReceiptDto Read(ReceiptForm form)
        {
            if (!form.TryReadAccount(out var method, out var accountId))
            {
                FieldErrors[nameof(form.Method)] = L("PublicRequiredField");
            }

            Require(nameof(form.Reference), form.Reference);
            Require(nameof(form.Amount), form.Amount);
            if (!FieldErrors.ContainsKey(nameof(form.Amount)) &&
                (!MoneyText.TryParse(form.Amount, out var amount) || amount <= 0))
            {
                FieldErrors[nameof(form.Amount)] = L("PublicAmountInvalid");
            }

            if (form.File == null)
            {
                FieldErrors[nameof(form.File)] = L("PublicReceiptRequired");
            }

            if (FieldErrors.Count > 0)
            {
                return null;
            }

            MoneyText.TryParse(form.Amount, out amount);

            return new GuestReceiptDto
            {
                Method = method,
                PaymentAccountId = accountId,
                Amount = amount,
                ReferenceNumber = form.Reference,
                File = form.File.OpenReadStream()
            };
        }

        protected void Require(string name, string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                FieldErrors[name] = L("PublicRequiredField");
            }
        }

        public string Day(DateOnly date)
        {
            return date.ToString("dddd d MMMM", CultureInfo.CurrentCulture);
        }

        /// <summary>Without a time of their own, patients come when the session starts.</summary>
        public string TimeOr(TimeOnly? time, TimeOnly sessionStart)
        {
            return time == null ? Format("PublicWithoutTimeShort", Time(sessionStart)) : Time(time.Value);
        }

        /// <returns>A class of site.css. The words say the same, so the colour is only a help.</returns>
        public static string StatusTone(AppointmentStatus status)
        {
            switch (status)
            {
                case AppointmentStatus.Confirmed:
                case AppointmentStatus.Completed: return "good";
                case AppointmentStatus.Pending:
                case AppointmentStatus.ReschedulingPending: return "waiting";
                default: return "bad";
            }
        }

        public string StatusText(AppointmentStatus status)
        {
            // Written out, so that the test of the texts sees each key
            switch (status)
            {
                case AppointmentStatus.Pending: return L("PublicStatus_Pending");
                case AppointmentStatus.Confirmed: return L("PublicStatus_Confirmed");
                case AppointmentStatus.ReschedulingPending: return L("PublicStatus_ReschedulingPending");
                case AppointmentStatus.Completed: return L("PublicStatus_Completed");
                case AppointmentStatus.CancelledByDoctor: return L("PublicStatus_CancelledByDoctor");
                case AppointmentStatus.CancelledByPatient: return L("PublicStatus_CancelledByPatient");
                case AppointmentStatus.NoShow: return L("PublicStatus_NoShow");
                default: throw new InvalidOperationException($"No text for {status}.");
            }
        }

        /// <summary>What happens to a deposit when the appointment is cancelled.</summary>
        public string DepositPolicy(bool isKept)
        {
            return L(isKept ? "PublicDepositKept" : "PublicDepositReturned");
        }

        public string Policy(int hours)
        {
            return hours == 0 ? L("PublicPolicyUntilStart") : Format("PublicPolicy", hours);
        }
    }
}

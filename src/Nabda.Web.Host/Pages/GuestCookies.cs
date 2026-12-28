using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using System;
using System.Security.Cryptography;
using System.Text.Json;

namespace Nabda.Web.Host.Pages
{
    /// <summary>A booking that waits for the code of the phone.</summary>
    public class PendingBooking
    {
        public const string Cookie = "nabda_booking";

        /// <summary>As long as the time is kept.</summary>
        public static readonly TimeSpan Lifetime = Bookings.AppointmentHold.Lifetime;

        public string Slug { get; set; }

        public string DoctorName { get; set; }

        public int BranchId { get; set; }

        public int ServiceId { get; set; }

        /// <summary>As in the list of times, see <see cref="PublicPages.Guests.SlotCode"/>.</summary>
        public string Slot { get; set; }

        public Guid PublicId { get; set; }

        public string Token { get; set; }

        /// <summary>Of the form that asked for the time, which can be sent twice.</summary>
        public Guid FormKey { get; set; }

        /// <summary>One for all attempts to confirm, so that they make one appointment.</summary>
        public Guid Key { get; set; }

        public string Phone { get; set; }

        public string FullName { get; set; }

        public string ConsentVersion { get; set; }

        public DateOnly Date { get; set; }

        public TimeOnly? Time { get; set; }

        public Guid Reference { get; set; }

        public bool CanSendBySms { get; set; }

        /// <summary>Set when the code was right and only the confirmation has to be sent again.</summary>
        public string Proof { get; set; }

        public DateTime ExpiresAt { get; set; }

        /// <summary>What to transfer before it is booked. Zero for payment at the clinic.</summary>
        public decimal DepositDue { get; set; }
    }

    /// <summary>An appointment that the visitor may see once they enter the code, or has entered it.</summary>
    public class AppointmentAccess
    {
        public const string Cookie = "nabda_appointment";

        public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);

        public string Number { get; set; }

        public string Phone { get; set; }

        public Guid Reference { get; set; }

        public bool CanSendBySms { get; set; }

        public bool IsVerified { get; set; }

        /// <summary>The account that the appointment was added to, so that it is added once.</summary>
        public long? AccountId { get; set; }
    }

    /// <summary>A patient who has signed in. Their account is read again for each page, see <see cref="StampHash"/>.</summary>
    public class AccountSession
    {
        public const string Cookie = "nabda_account";

        public static readonly TimeSpan Lifetime = TimeSpan.FromHours(2);

        /// <summary>If they asked to stay signed in.</summary>
        public static readonly TimeSpan LongLifetime = TimeSpan.FromDays(30);

        public long UserId { get; set; }

        /// <summary>Of the password that was used. Another password makes the cookie useless.</summary>
        public string StampHash { get; set; }
    }

    /// <summary>A phone on its way to a new account or a new password.</summary>
    public class AccountCode
    {
        public const string Cookie = "nabda_account_code";

        public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(20);

        public string Phone { get; set; }

        public Guid Reference { get; set; }

        public bool CanSendBySms { get; set; }

        /// <summary>Set when the code was right.</summary>
        public string Proof { get; set; }
    }

    /// <summary>Tells the owner's browser from a stranger's, see <see cref="Authorization.Login.KnownDeviceManager"/>.</summary>
    public class AccountDevice
    {
        public const string Cookie = "nabda_account_device";

        public string Token { get; set; }
    }

    /// <summary>
    /// What a visitor has entered so far, in their own browser. It is encrypted, no script can read it, and it is gone
    /// after a few minutes. So no patient data is in an address, and none is on the server before it is confirmed.
    /// </summary>
    public class GuestCookies
    {
        private readonly IDataProtectionProvider _protection;

        public GuestCookies(IDataProtectionProvider protection)
        {
            _protection = protection;
        }

        public void Write<T>(HttpContext context, string name, T value, TimeSpan lifetime)
        {
            var text = Protector(name).Protect(JsonSerializer.Serialize(value), lifetime);
            var options = Options(context);
            options.MaxAge = lifetime;
            context.Response.Cookies.Append(name, text, options);
        }

        /// <returns>Null if there is none, or it is too old or not ours.</returns>
        public T Read<T>(HttpContext context, string name)
            where T : class
        {
            var text = context.Request.Cookies[name];
            if (string.IsNullOrEmpty(text))
            {
                return null;
            }

            try
            {
                return JsonSerializer.Deserialize<T>(Protector(name).Unprotect(text));
            }
            catch (Exception exception) when (exception is CryptographicException || exception is JsonException)
            {
                return null;
            }
        }

        public void Delete(HttpContext context, string name)
        {
            context.Response.Cookies.Delete(name, Options(context));
        }

        private static CookieOptions Options(HttpContext context)
        {
            return new CookieOptions
            {
                HttpOnly = true,
                Secure = context.Request.IsHttps,
                SameSite = SameSiteMode.Strict,
                IsEssential = true
            };
        }

        private ITimeLimitedDataProtector Protector(string name)
        {
            return _protection.CreateProtector("Nabda.PublicPages", name).ToTimeLimitedDataProtector();
        }
    }
}

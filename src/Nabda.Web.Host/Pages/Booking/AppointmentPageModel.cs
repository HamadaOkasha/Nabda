using Abp.Localization;
using Microsoft.AspNetCore.Mvc;
using Nabda.PublicPages;
using Nabda.PublicPages.Dto;
using Nabda.Validation;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages.Booking
{
    /// <summary>A page about one appointment, for a visitor who has entered the code of its phone.</summary>
    public abstract class AppointmentPageModel : GuestPageModel
    {
        private readonly IPatientAccountAppService _accounts;

        protected AppointmentPageModel(
            ILocalizationManager localizationManager,
            PublicSiteAddress address,
            GuestCookies cookies,
            IGuestAppointmentAppService appointments,
            IPatientAccountAppService accounts)
            : base(localizationManager, address, cookies)
        {
            Appointments = appointments;
            _accounts = accounts;
        }

        /// <summary>Whether to tell them about accounts.</summary>
        public bool IsInAccount => Access.AccountId != null;

        protected IGuestAppointmentAppService Appointments { get; }

        protected AppointmentAccess Access { get; private set; }

        public GuestAppointmentDto Appointment { get; private set; }

        /// <returns>Where to go instead, or null if the appointment was read.</returns>
        protected async Task<IActionResult> LoadAsync()
        {
            Access = Cookies.Read<AppointmentAccess>(HttpContext, AppointmentAccess.Cookie);
            Appointment = Access?.IsVerified == true ? await Appointments.FindAsync(Access.Number, Access.Phone) : null;

            if (Appointment == null)
            {
                return Redirect(PublicSiteAddress.TrackingPath(Language));
            }

            await AddToAccountAsync();

            return null;
        }

        /// <summary>A signed-in patient who books or finds an appointment of their phone sees it in their list from now on.</summary>
        private async Task AddToAccountAsync()
        {
            var session = Cookies.Read<AccountSession>(HttpContext, AccountSession.Cookie);
            if (session == null || Access.AccountId == session.UserId)
            {
                return;
            }

            var account = await _accounts.FindSignedInAsync(session.UserId, session.StampHash);
            if (account != null && PhoneNumbers.TryNormalize(Access.Phone, out var phone) && phone == account.Phone &&
                await _accounts.LinkAsync(account, Access.Number))
            {
                Access.AccountId = account.UserId;
                Cookies.Write(HttpContext, AppointmentAccess.Cookie, Access, AppointmentAccess.Lifetime);
            }
        }
    }
}

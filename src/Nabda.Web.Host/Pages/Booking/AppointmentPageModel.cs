using Abp.Localization;
using Microsoft.AspNetCore.Mvc;
using Nabda.PublicPages;
using Nabda.PublicPages.Dto;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages.Booking
{
    /// <summary>A page about one appointment, for a visitor who has entered the code of its phone.</summary>
    public abstract class AppointmentPageModel : GuestPageModel
    {
        protected AppointmentPageModel(
            ILocalizationManager localizationManager,
            PublicSiteAddress address,
            GuestCookies cookies,
            IGuestAppointmentAppService appointments)
            : base(localizationManager, address, cookies)
        {
            Appointments = appointments;
        }

        protected IGuestAppointmentAppService Appointments { get; }

        protected AppointmentAccess Access { get; private set; }

        public GuestAppointmentDto Appointment { get; private set; }

        /// <returns>Where to go instead, or null if the appointment was read.</returns>
        protected async Task<IActionResult> LoadAsync()
        {
            Access = Cookies.Read<AppointmentAccess>(HttpContext, AppointmentAccess.Cookie);
            Appointment = Access?.IsVerified == true ? await Appointments.FindAsync(Access.Number, Access.Phone) : null;

            return Appointment == null ? Redirect(PublicSiteAddress.TrackingPath(Language)) : null;
        }
    }
}

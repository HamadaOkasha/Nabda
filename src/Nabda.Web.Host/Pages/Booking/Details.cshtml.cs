using Abp.Domain.Uow;
using Abp.Localization;
using Abp.UI;
using Microsoft.AspNetCore.Mvc;
using Nabda.Bookings;
using Nabda.PublicPages;
using System;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages.Booking
{
    /// <summary>One appointment, where the patient can cancel it.</summary>
    [UnitOfWork(IsDisabled = true)]
    public class DetailsModel : AppointmentPageModel
    {
        public DetailsModel(
            ILocalizationManager localizationManager,
            PublicSiteAddress address,
            GuestCookies cookies,
            IGuestAppointmentAppService appointments)
            : base(localizationManager, address, cookies, appointments)
        {
        }

        public override string Title => L("PublicTrackTitle");

        public string Status
        {
            get
            {
                // Written out, so that the test of the texts sees each key
                switch (Appointment.Status)
                {
                    case AppointmentStatus.Pending: return L("PublicStatus_Pending");
                    case AppointmentStatus.Confirmed: return L("PublicStatus_Confirmed");
                    case AppointmentStatus.ReschedulingPending: return L("PublicStatus_ReschedulingPending");
                    case AppointmentStatus.Completed: return L("PublicStatus_Completed");
                    case AppointmentStatus.CancelledByDoctor: return L("PublicStatus_CancelledByDoctor");
                    case AppointmentStatus.CancelledByPatient: return L("PublicStatus_CancelledByPatient");
                    case AppointmentStatus.NoShow: return L("PublicStatus_NoShow");
                    default: throw new InvalidOperationException($"No text for {Appointment.Status}.");
                }
            }
        }

        public string Message
        {
            get
            {
                switch (Appointment.Status)
                {
                    case AppointmentStatus.Pending: return L("PublicAppointmentPending");
                    case AppointmentStatus.Confirmed: return L("PublicAppointmentConfirmed");
                    default: return null;
                }
            }
        }

        public bool IsOpen => Appointment.Status == AppointmentStatus.Pending ||
            Appointment.Status == AppointmentStatus.Confirmed || Appointment.Status == AppointmentStatus.ReschedulingPending;

        public async Task<IActionResult> OnGetAsync()
        {
            return await LoadAsync() ?? Page();
        }

        public async Task<IActionResult> OnPostCancelAsync()
        {
            var elsewhere = await LoadAsync();
            if (elsewhere != null)
            {
                return elsewhere;
            }

            try
            {
                await Appointments.CancelAsync(Access.Number, Access.Phone);
            }
            catch (UserFriendlyException exception)
            {
                Error = exception.Message;
                return Page();
            }

            return Redirect($"/{Language}/booking/details");
        }
    }
}

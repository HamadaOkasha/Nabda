using Abp.Domain.Uow;
using Abp.Localization;
using Abp.UI;
using Microsoft.AspNetCore.Mvc;
using Nabda.Bookings;
using Nabda.Payments;
using Nabda.PublicPages;
using Nabda.PublicPages.Dto;
using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages.Booking
{
    /// <summary>One appointment, where the patient can cancel it or send another receipt.</summary>
    [UnitOfWork(IsDisabled = true)]
    [RequestSizeLimit(ReceiptForm.MaxRequestBytes)]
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

        [BindProperty]
        public ReceiptForm Receipt { get; set; } = new ReceiptForm();

        public ReceiptFormView ReceiptView => new ReceiptFormView
        {
            Page = this,
            Form = Receipt,
            Handler = "Receipt",
            Accounts = Appointment.PaymentAccounts
        };

        public decimal Paid => Appointment.Payments
            .Where(p => p.Status == AppointmentPaymentReview.Accepted).Sum(p => p.Amount) - Appointment.Refunded;

        public GuestPaymentDto LastPayment => Appointment.Payments.LastOrDefault();

        public string Message
        {
            get
            {
                switch (Appointment.Status)
                {
                    case AppointmentStatus.Pending when LastPayment?.Status == AppointmentPaymentReview.Waiting:
                        return L("PublicReceiptWaiting");
                    case AppointmentStatus.Pending when LastPayment?.Status == AppointmentPaymentReview.Rejected:
                        return null;
                    case AppointmentStatus.Pending when Appointment.PaymentAccounts != null:
                        return L("PublicDepositLeft");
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
            var elsewhere = await LoadAsync();
            if (elsewhere != null)
            {
                return elsewhere;
            }

            Receipt.Amount = Math.Max(0, Appointment.DepositDue - Paid).ToString("0.##", CultureInfo.InvariantCulture);

            return Page();
        }

        public async Task<IActionResult> OnPostReceiptAsync()
        {
            var elsewhere = await LoadAsync();
            if (elsewhere != null)
            {
                return elsewhere;
            }

            if (Appointment.PaymentAccounts == null)
            {
                return Redirect($"/{Language}/booking/details"); // Sent twice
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
                    await Appointments.SendReceiptAsync(Access.Number, Access.Phone, receipt);
                }
                catch (UserFriendlyException exception)
                {
                    Error = exception.Message;
                    return Page();
                }
            }

            return Redirect($"/{Language}/booking/details");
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

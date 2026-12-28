using Abp.Domain.Uow;
using Abp.Localization;
using Abp.UI;
using Microsoft.AspNetCore.Mvc;
using Nabda.Payments;
using Nabda.PublicPages;
using Nabda.PublicPages.Dto;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages.Booking
{
    /// <summary>The doctor will not be there: the patient chooses another time, or cancels and gets their money back.</summary>
    [UnitOfWork(IsDisabled = true)]
    public class AwayModel : AppointmentPageModel
    {
        public AwayModel(
            ILocalizationManager localizationManager,
            PublicSiteAddress address,
            GuestCookies cookies,
            IGuestAppointmentAppService appointments,
            IPatientAccountAppService accounts)
            : base(localizationManager, address, cookies, appointments, accounts)
        {
        }

        [BindProperty(SupportsGet = true)]
        public DateOnly? From { get; set; }

        [BindProperty(SupportsGet = true)]
        public int? Branch { get; set; }

        [BindProperty]
        public Guid Key { get; set; }

        [BindProperty]
        public string Slot { get; set; }

        public GuestAwayDto Away { get; private set; }

        /// <summary>Also a transfer that the clinic has not looked at yet.</summary>
        public bool HasPaid => Appointment.Payments.Any(p => p.Status != AppointmentPaymentReview.Rejected);

        public TimeButtonsView TimeButtons => new TimeButtonsView
        {
            Page = this,
            Times = Away.Times,
            From = From,
            Query = $"branch={Away.BranchId}&"
        };

        public override string Title => L("PublicAwayTitle");

        public async Task<IActionResult> OnGetAsync()
        {
            return await LoadAsync() ?? await ShowAsync();
        }

        public Task<IActionResult> OnPostAsync()
        {
            return DecideAsync(() => Appointments.ChooseAsync(Access.Number, Access.Phone, Key, Branch ?? 0, Slot));
        }

        public Task<IActionResult> OnPostDeclineAsync()
        {
            return DecideAsync(() => Appointments.DeclineAsync(Access.Number, Access.Phone));
        }

        private async Task<IActionResult> DecideAsync(Func<Task> decide)
        {
            var elsewhere = await LoadAsync();
            if (elsewhere != null)
            {
                return elsewhere;
            }

            // Otherwise it is decided already: sent twice, or by the clinic
            if (Appointment.IsDoctorAway)
            {
                try
                {
                    await decide();
                }
                catch (UserFriendlyException exception)
                {
                    Error = exception.Message;
                    return await ShowAsync();
                }
            }

            return Redirect($"/{Language}/booking/details");
        }

        private async Task<IActionResult> ShowAsync()
        {
            Key = Guid.NewGuid();
            ModelState.Clear();
            Away = await Appointments.FindAwayAsync(Access.Number, Access.Phone, Branch, From);

            return Away == null ? Redirect($"/{Language}/booking/details") : (IActionResult)Page();
        }
    }
}

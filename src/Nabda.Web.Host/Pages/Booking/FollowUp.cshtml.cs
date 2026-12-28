using Abp.Domain.Uow;
using Abp.Localization;
using Abp.UI;
using Microsoft.AspNetCore.Mvc;
using Nabda.PublicPages;
using Nabda.PublicPages.Dto;
using System;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages.Booking
{
    /// <summary>The patient books a follow-up of a visit that is over. Their browser then shows the new appointment.</summary>
    [UnitOfWork(IsDisabled = true)]
    public class FollowUpModel : AppointmentPageModel
    {
        public FollowUpModel(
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

        public GuestFollowUpDto FollowUp { get; private set; }

        public TimeButtonsView TimeButtons => new TimeButtonsView
        {
            Page = this,
            Times = FollowUp.Times,
            From = From,
            Query = $"branch={FollowUp.BranchId}&"
        };

        public override string Title => L("PublicFollowUpBook");

        public async Task<IActionResult> OnGetAsync()
        {
            return await LoadAsync() ?? await ShowAsync();
        }

        public async Task<IActionResult> OnPostAsync()
        {
            var elsewhere = await LoadAsync();
            if (elsewhere != null)
            {
                return elsewhere;
            }

            if (Appointment.FollowUpUntil == null)
            {
                return Redirect($"/{Language}/booking/details"); // Sent twice: the browser has the new one
            }

            try
            {
                Access.Number = await Appointments.BookFollowUpAsync(
                    Access.Number, Access.Phone, Key, Branch ?? 0, Slot, Language);
            }
            catch (UserFriendlyException exception)
            {
                Error = exception.Message;
                return await ShowAsync();
            }

            // A new appointment, which their account does not know yet
            Access.AccountId = null;
            Cookies.Write(HttpContext, AppointmentAccess.Cookie, Access, AppointmentAccess.Lifetime);

            return Redirect($"/{Language}/booking/details");
        }

        private async Task<IActionResult> ShowAsync()
        {
            Key = Guid.NewGuid();
            ModelState.Clear();
            FollowUp = await Appointments.FindFollowUpAsync(Access.Number, Access.Phone, Branch, From);

            return FollowUp == null ? Redirect($"/{Language}/booking/details") : (IActionResult)Page();
        }
    }
}

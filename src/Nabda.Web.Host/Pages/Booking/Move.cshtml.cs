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
    /// <summary>The patient moves their appointment to another free time.</summary>
    [UnitOfWork(IsDisabled = true)]
    public class MoveModel : AppointmentPageModel
    {
        public MoveModel(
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

        [BindProperty]
        public Guid Key { get; set; }

        [BindProperty]
        public string Slot { get; set; }

        public PublicTimesDto Times { get; private set; }

        public TimeButtonsView TimeButtons => new TimeButtonsView { Page = this, Times = Times, From = From };

        public override string Title => L("PublicMoveAppointment");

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

            try
            {
                await Appointments.MoveAsync(Access.Number, Access.Phone, Key, Slot);
            }
            catch (UserFriendlyException exception)
            {
                Error = exception.Message;
                return await ShowAsync();
            }

            return Redirect($"/{Language}/booking/details");
        }

        private async Task<IActionResult> ShowAsync()
        {
            Key = Guid.NewGuid();
            ModelState.Clear();
            Times = await Appointments.GetNewTimesAsync(Access.Number, Access.Phone, From);

            return Times == null ? Redirect($"/{Language}/booking/details") : (IActionResult)Page();
        }
    }
}

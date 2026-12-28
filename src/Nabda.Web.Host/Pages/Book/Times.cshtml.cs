using Abp.Domain.Uow;
using Abp.Localization;
using Microsoft.AspNetCore.Mvc;
using Nabda.PublicPages;
using Nabda.PublicPages.Dto;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages.Book
{
    /// <summary>The first step of a booking: the branch, the service and the time.</summary>
    [UnitOfWork(IsDisabled = true)]
    public class TimesModel : GuestPageModel
    {
        private readonly IPublicDoctorAppService _doctors;
        private readonly IGuestBookingAppService _bookings;

        public TimesModel(
            ILocalizationManager localizationManager,
            PublicSiteAddress address,
            GuestCookies cookies,
            IPublicDoctorAppService doctors,
            IGuestBookingAppService bookings)
            : base(localizationManager, address, cookies)
        {
            _doctors = doctors;
            _bookings = bookings;
        }

        [BindProperty(SupportsGet = true)]
        public int? Branch { get; set; }

        [BindProperty(SupportsGet = true)]
        public int? Service { get; set; }

        [BindProperty(SupportsGet = true)]
        public DateOnly? From { get; set; }

        public PublicDoctorDto Doctor { get; private set; }

        public List<PublicServiceDto> Services { get; private set; }

        /// <summary>Null until a branch and a service are chosen.</summary>
        public PublicTimesDto Times { get; private set; }

        public override string Title => Format("PublicBookTitle", Doctor.Name);

        public override string PathIn(string language)
        {
            return PublicSiteAddress.BookPath(language, Doctor.Slug) + Request.QueryString;
        }

        public async Task<IActionResult> OnGetAsync(string slug)
        {
            Doctor = await _doctors.FindAsync(slug);
            if (Doctor == null)
            {
                return NotFound();
            }

            if (Doctor.BookingState != PublicBookingState.Open)
            {
                return Redirect(PublicSiteAddress.DoctorPath(Language, Doctor.Slug));
            }

            Services = Doctor.Services.Where(s => s.CanBook).ToList();
            // Nothing to choose between
            Branch = Doctor.Branches.Count == 1 ? Doctor.Branches[0].Id : Branch;
            Service = Services.Count == 1 ? Services[0].Id : Service;

            var service = Services.SingleOrDefault(s => s.Id == Service);
            if (service == null || Doctor.Branches.All(b => b.Id != Branch))
            {
                return Page();
            }

            if (!service.BranchIds.Contains(Branch.Value))
            {
                Error = L("PublicServiceNotInBranch");
                return Page();
            }

            Times = await _bookings.GetTimesAsync(Doctor.Slug, Branch.Value, service.Id, From);
            return Page();
        }

        public IEnumerable<IGrouping<DateOnly, PublicSlotDto>> Days => Times.Slots.GroupBy(s => s.Date);
    }
}

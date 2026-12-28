using Abp.Domain.Uow;
using Abp.Localization;
using Abp.Timing;
using Abp.UI;
using Microsoft.AspNetCore.Mvc;
using Nabda.Patients;
using Nabda.PublicPages;
using Nabda.PublicPages.Dto;
using Nabda.Services;
using Nabda.Validation;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages.Book
{
    /// <summary>The second step: who it is for, and their consent. It keeps the time and sends the code.</summary>
    [UnitOfWork(IsDisabled = true)]
    public class DetailsModel : GuestPageModel
    {
        private readonly IPublicDoctorAppService _doctors;
        private readonly IGuestBookingAppService _bookings;
        private readonly IPatientAccountAppService _accounts;
        private PendingBooking _pending;

        public DetailsModel(
            ILocalizationManager localizationManager,
            PublicSiteAddress address,
            GuestCookies cookies,
            IPublicDoctorAppService doctors,
            IGuestBookingAppService bookings,
            IPatientAccountAppService accounts)
            : base(localizationManager, address, cookies)
        {
            _doctors = doctors;
            _bookings = bookings;
            _accounts = accounts;
        }

        [BindProperty(SupportsGet = true)]
        public int Branch { get; set; }

        [BindProperty(SupportsGet = true)]
        public int Service { get; set; }

        [BindProperty(SupportsGet = true)]
        public string Slot { get; set; }

        [BindProperty]
        public Guid Key { get; set; }

        [BindProperty]
        public string FullName { get; set; }

        [BindProperty]
        public string Phone { get; set; }

        /// <summary>This and the next two are asked only for a procedure that needs them. As typed.</summary>
        [BindProperty]
        public string Age { get; set; }

        [BindProperty]
        public string Gender { get; set; }

        [BindProperty]
        public bool HasReferral { get; set; }

        /// <summary>The version of the text that was shown next to the box, if it was ticked.</summary>
        [BindProperty]
        public string Consent { get; set; }

        public PublicDoctorDto Doctor { get; private set; }

        public PublicBranchDto BranchDetails { get; private set; }

        public PublicServiceDto ServiceDetails { get; private set; }

        /// <summary>Null if the time is not free any more.</summary>
        public PublicOfferDto Offer { get; private set; }

        public bool AsksAge => ServiceDetails.Requirements?.MinAge != null || ServiceDetails.Requirements?.MaxAge != null;

        public string ConsentVersion => ConsentText.CurrentVersion;

        public string ConsentWords => ConsentText.Text;

        public override string Title => Format("PublicBookTitle", Doctor.Name);

        public string TimesPath =>
            FormattableString.Invariant($"{PublicSiteAddress.BookPath(Language, Doctor.Slug)}?branch={Branch}&service={Service}");

        public override string PathIn(string language)
        {
            return $"/{language}/book/details/{Doctor.Slug}{Request.QueryString}";
        }

        public async Task<IActionResult> OnGetAsync(string slug)
        {
            if (!await LoadAsync(slug))
            {
                return NotFound();
            }

            Key = Guid.NewGuid();
            if (IsHeld)
            {
                (FullName, Phone) = (_pending.FullName, LocalPhone(_pending.Phone));
            }
            else
            {
                await FillFromAccountAsync();
            }

            Error = Offer == null ? L("BookingNotAvailable") : null;

            return Page();
        }

        public async Task<IActionResult> OnPostAsync(string slug)
        {
            if (!await LoadAsync(slug))
            {
                return NotFound();
            }

            Require(nameof(FullName), FullName);
            Require(nameof(Phone), Phone);
            if (!FieldErrors.ContainsKey(nameof(Phone)) && !PhoneNumbers.TryNormalize(Phone, out _))
            {
                FieldErrors[nameof(Phone)] = L("InvalidPhoneNumber");
            }

            var answers = ReadAnswers();
            if (Consent != ConsentVersion)
            {
                FieldErrors[nameof(Consent)] = L("PatientConsentRequired");
            }

            if (FieldErrors.Count > 0)
            {
                return Page();
            }

            HeldTimeDto held;
            try
            {
                // Another time was being booked: the visitor has gone back
                if (_pending != null && _pending.FormKey != Key)
                {
                    await _bookings.ReleaseAsync(_pending.Slug, _pending.PublicId, _pending.Token);
                    Cookies.Delete(HttpContext, PendingBooking.Cookie);
                }

                held = await _bookings.HoldAsync(new HoldTimeDto
                {
                    Slug = Doctor.Slug,
                    BranchId = Branch,
                    ServiceId = Service,
                    Slot = Slot,
                    Key = Key,
                    FullName = FullName,
                    Phone = Phone,
                    Age = answers.Age,
                    Gender = answers.Gender,
                    HasReferral = answers.HasReferral,
                    ConsentVersion = Consent
                });
            }
            catch (UserFriendlyException exception)
            {
                Error = exception.Message;
                Key = Guid.NewGuid(); // The next try is a new request: this one may have kept a time and given it back
                ModelState.Clear(); // Or the form shows the old key
                return Page();
            }

            Cookies.Write(HttpContext, PendingBooking.Cookie, new PendingBooking
            {
                Slug = Doctor.Slug,
                DoctorName = Doctor.Name,
                BranchId = Branch,
                ServiceId = Service,
                Slot = Slot,
                PublicId = held.PublicId,
                Token = held.Token,
                FormKey = Key,
                Key = Guid.NewGuid(),
                Phone = held.Phone,
                FullName = held.FullName,
                ConsentVersion = Consent,
                Date = held.Date,
                Time = held.Time,
                Reference = held.Code.Reference,
                CanSendBySms = held.Code.CanSendBySms,
                ExpiresAt = held.ExpiresAt,
                DepositDue = held.DepositDue
            }, held.ExpiresAt - Clock.Now);

            return Redirect($"/{Language}/book/code");
        }

        /// <summary>Whether something is missing. Whether the procedure suits the patient is for the booking to say.</summary>
        private PatientAnswers ReadAnswers()
        {
            int? age = null;
            if (AsksAge)
            {
                age = MoneyText.TryParse(Age, out var years) && years % 1 == 0 && years >= 0 &&
                      years <= ProcedureRequirement.MaxPatientAge ? (int)years : (int?)null;
                if (age == null)
                {
                    FieldErrors[nameof(Age)] = L("PatientAgeRequired");
                }
            }

            var gender = Gender == "1" ? Services.Gender.Male : Gender == "2" ? Services.Gender.Female : (Gender?)null;
            if (ServiceDetails.Requirements?.Gender != null && gender == null)
            {
                FieldErrors[nameof(Gender)] = L("PatientGenderRequired");
            }

            if (ServiceDetails.Requirements?.ReferralRequired == true && !HasReferral)
            {
                FieldErrors[nameof(HasReferral)] = L("PatientReferralRequired");
            }

            return new PatientAnswers(age, gender, HasReferral);
        }

        /// <summary>They can still book for someone else.</summary>
        private async Task FillFromAccountAsync()
        {
            var session = Cookies.Read<AccountSession>(HttpContext, AccountSession.Cookie);
            var account = session == null ? null : await _accounts.FindSignedInAsync(session.UserId, session.StampHash);
            if (account != null)
            {
                (FullName, Phone) = (account.FullName, LocalPhone(account.Phone));
            }
        }

        /// <summary>Whether the visitor keeps this time already and has come back to change something.</summary>
        private bool IsHeld =>
            _pending != null && _pending.Slug == Doctor.Slug && _pending.Slot == Slot && _pending.ServiceId == Service;

        private async Task<bool> LoadAsync(string slug)
        {
            Doctor = await _doctors.FindAsync(slug);
            BranchDetails = Doctor?.Branches.SingleOrDefault(b => b.Id == Branch);
            ServiceDetails = Doctor?.Services.SingleOrDefault(s => s.Id == Service && s.CanBook);
            if (BranchDetails == null || ServiceDetails == null || !ServiceDetails.BranchIds.Contains(Branch))
            {
                return false;
            }

            _pending = Cookies.Read<PendingBooking>(HttpContext, PendingBooking.Cookie);
            Offer = await _bookings.FindOfferAsync(
                Doctor.Slug, Branch, Service, Slot, _pending?.PublicId, _pending?.Token);
            return true;
        }
    }
}

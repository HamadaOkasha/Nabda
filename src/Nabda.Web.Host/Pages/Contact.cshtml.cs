using Abp.Localization;
using Nabda.Configuration.Dto;
using Nabda.PublicPages;
using Nabda.Validation;
using System;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages
{
    public class ContactModel : PublicPageModel
    {
        private const string WhatsAppNumber = "https://wa.me/";

        private readonly PublicContacts _contacts;

        public ContactModel(ILocalizationManager localizationManager, PublicSiteAddress address, PublicContacts contacts)
            : base(localizationManager, address)
        {
            _contacts = contacts;
        }

        public override string Title => L("PublicContact");

        public override string Description => L("PublicContactAppointment");

        public string Phone { get; private set; }

        public string WhatsApp { get; private set; }

        /// <summary>Null if the link is not one of a number, such as a channel.</summary>
        public string WhatsAppPhone => WhatsApp.StartsWith(WhatsAppNumber, StringComparison.Ordinal) &&
            PhoneNumbers.TryNormalize("+" + WhatsApp.Substring(WhatsAppNumber.Length), out var phone)
            ? LocalPhone(phone)
            : null;

        public string Email { get; private set; }

        public bool IsEmpty => string.IsNullOrWhiteSpace(Phone + WhatsApp + Email);

        public async Task OnGetAsync()
        {
            ContactLinksDto links = await _contacts.GetAsync();
            Phone = links.Phone;
            WhatsApp = links.WhatsApp;
            Email = _contacts.Email;
        }
    }
}

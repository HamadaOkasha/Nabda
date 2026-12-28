using Abp.Localization;
using Microsoft.Extensions.Options;
using Nabda.PublicPages;

namespace Nabda.Web.Host.Pages
{
    public class ContactModel : PublicPageModel
    {
        public ContactModel(
            ILocalizationManager localizationManager, PublicSiteAddress address, IOptions<ContactOptions> contact)
            : base(localizationManager, address)
        {
            Contact = contact.Value;
        }

        public override string Title => L("PublicContact");

        public override string Description => L("PublicContactAppointment");

        public ContactOptions Contact { get; }
    }
}

using Abp.Localization;
using Nabda.PublicPages;

namespace Nabda.Web.Host.Pages
{
    public class AboutModel : PublicPageModel
    {
        public AboutModel(ILocalizationManager localizationManager, PublicSiteAddress address)
            : base(localizationManager, address)
        {
        }

        public override string Title => L("PublicAboutNabda");

        public override string Description => L("PublicAboutWhat");
    }
}

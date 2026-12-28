using Abp.Localization;
using Nabda.PublicPages;

namespace Nabda.Web.Host.Pages
{
    public class IndexModel : PublicPageModel
    {
        public IndexModel(ILocalizationManager localizationManager, PublicSiteAddress address)
            : base(localizationManager, address)
        {
        }

        public override string Title => L("PublicHomeTitle");

        public override string Description => L("PublicHomeSentence");
    }
}

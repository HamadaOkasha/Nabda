using Abp.Localization;
using Nabda.PublicPages;

namespace Nabda.Web.Host.Pages.Account
{
    /// <summary>For the owner of a phone whose account the platform has stopped.</summary>
    public class StoppedModel : GuestPageModel
    {
        public StoppedModel(ILocalizationManager localizationManager, PublicSiteAddress address, GuestCookies cookies)
            : base(localizationManager, address, cookies)
        {
        }

        public override string Title => L("PublicAccountStopped");
    }
}

using Abp.Localization;
using Nabda.PublicPages;
using System;

namespace Nabda.Web.Host.Pages
{
    public class PrivacyModel : PublicPageModel
    {
        public PrivacyModel(ILocalizationManager localizationManager, PublicSiteAddress address)
            : base(localizationManager, address)
        {
        }

        public override string Title => L("PublicPrivacy");

        public override string Description => L("PublicPrivacyDescription");

        public override bool IsIndexable => PrivacyPolicy.IsApproved;

        public string[] Paragraphs => PrivacyPolicy.Text.Split(
            new[] { "\r\n\r\n", "\n\n" }, StringSplitOptions.RemoveEmptyEntries);
    }
}

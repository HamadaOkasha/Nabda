using Abp.Localization;
using Nabda.PublicPages;

namespace Nabda.Web.Host.Pages
{
    /// <summary>What the form for a code shows, whatever the code is for.</summary>
    public abstract class CodePageModel : GuestPageModel
    {
        protected CodePageModel(ILocalizationManager localizationManager, PublicSiteAddress address, GuestCookies cookies)
            : base(localizationManager, address, cookies)
        {
        }

        public override string Title => L("PublicCodeTitle");

        public abstract string Phone { get; }

        public abstract bool CanSendBySms { get; }

        public abstract string SubmitText { get; }

        /// <summary>False when the code was right and only the last step failed.</summary>
        public virtual bool NeedsCode => true;

        /// <summary>Good news, such as that a code was sent again.</summary>
        public string Notice { get; protected set; }
    }
}

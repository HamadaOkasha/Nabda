using Abp.Localization;
using Nabda.PublicPages;
using Nabda.PublicPages.Dto;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages
{
    public class IndexModel : PublicPageModel
    {
        private readonly IPublicDirectoryAppService _directory;

        public IndexModel(
            ILocalizationManager localizationManager, PublicSiteAddress address, IPublicDirectoryAppService directory)
            : base(localizationManager, address)
        {
            _directory = directory;
        }

        public PublicDirectoryDto Directory { get; private set; }

        public override string Title => L("PublicHomeTitle");

        public override string Description => L("PublicHomeSentence");

        public async Task OnGetAsync()
        {
            Directory = await _directory.GetAsync();
        }
    }
}

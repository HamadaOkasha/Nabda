using Abp.Localization;
using Nabda.PublicPages;
using Nabda.PublicPages.Dto;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages
{
    public class IndexModel : DoctorListPageModel
    {
        private const int DoctorCount = 6;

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

        protected override string Path(string language, int number)
        {
            return "/" + language;
        }

        public async Task OnGetAsync()
        {
            Directory = await _directory.GetAsync();
            // The first ones of the search page. All of them are one link further
            Result = await _directory.SearchAsync(new PublicSearchInput());
            Result.Doctors = Result.Doctors.Take(DoctorCount).ToList();
            Result.PageCount = 1;
        }
    }
}

using Abp.Localization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Nabda.PublicPages;
using Nabda.PublicPages.Dto;
using System.Globalization;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages
{
    /// <summary>The search for a doctor. Without a search it lists all of them.</summary>
    public class DoctorsModel : DoctorListPageModel
    {
        private readonly IPublicDirectoryAppService _directory;

        public DoctorsModel(
            ILocalizationManager localizationManager, PublicSiteAddress address, IPublicDirectoryAppService directory)
            : base(localizationManager, address)
        {
            _directory = directory;
        }

        [BindProperty(SupportsGet = true, Name = "q")]
        public string Text { get; set; }

        [BindProperty(SupportsGet = true)]
        public int? Specialty { get; set; }

        [BindProperty(SupportsGet = true)]
        public int? Place { get; set; }

        public PublicDirectoryDto Directory { get; private set; }

        public override string Title => Numbered(L("PublicSearchTitle"));

        public override string Description => L("PublicSearchDescription");

        /// <summary>Search engines get the doctors from the full list, not from every search that people make.</summary>
        public override bool IsIndexable => !IsFiltered && Result.TotalCount > 0;

        public bool IsFiltered => !string.IsNullOrEmpty(Text) || Specialty != null || Place != null;

        public override string StructuredData => ListData();

        public SearchForm Form => new SearchForm
        {
            Page = this, Directory = Directory, Text = Text, Specialty = Specialty, Place = Place
        };

        protected override string Path(string language, int number)
        {
            var query = new QueryString();
            query = string.IsNullOrEmpty(Text) ? query : query.Add("q", Text);
            query = Specialty == null ? query : query.Add("specialty", Specialty.Value.ToString(CultureInfo.InvariantCulture));
            query = Place == null ? query : query.Add("place", Place.Value.ToString(CultureInfo.InvariantCulture));

            return PublicSiteAddress.SearchPath(language) + WithNumber(query, number).ToUriComponent();
        }

        public async Task<IActionResult> OnGetAsync()
        {
            if (!ReadNumber())
            {
                return NotFound();
            }

            // The form does not let anyone write more
            Text = (Text ?? "").Trim();
            Text = Text.Length > DoctorSearchWords.MaxTextLength ? Text.Substring(0, DoctorSearchWords.MaxTextLength) : Text;

            Result = await _directory.SearchAsync(
                new PublicSearchInput { Text = Text, SpecialtyId = Specialty, PlaceId = Place, Page = Number });
            if (Number > 1 && Result.Doctors.Count == 0)
            {
                return NotFound();
            }

            Directory = await _directory.GetAsync();
            return Page();
        }
    }
}

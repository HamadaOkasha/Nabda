using Nabda.PublicPages.Dto;

namespace Nabda.Web.Host.Pages
{
    /// <summary>What _SearchForm shows.</summary>
    public class SearchForm
    {
        public PublicPageModel Page { get; set; }

        public PublicDirectoryDto Directory { get; set; }

        public string Text { get; set; }

        public int? Specialty { get; set; }

        public int? Place { get; set; }
    }
}

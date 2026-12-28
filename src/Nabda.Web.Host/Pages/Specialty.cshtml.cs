using Abp.Localization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Nabda.PublicPages;
using Nabda.PublicPages.Dto;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages
{
    /// <summary>The doctors of a specialty, in one markaz or in all, for people who search with a search engine.</summary>
    public class SpecialtyModel : DoctorListPageModel
    {
        private readonly IPublicDirectoryAppService _directory;

        public SpecialtyModel(
            ILocalizationManager localizationManager, PublicSiteAddress address, IPublicDirectoryAppService directory)
            : base(localizationManager, address)
        {
            _directory = directory;
        }

        public PublicDoctorListDto List { get; private set; }

        public string Heading => List.Place == null
            ? Format("PublicListTitle", List.Specialty.Name)
            : Format("PublicListTitleWithPlace", List.Specialty.Name, List.Place.Name);

        public override string Title => Numbered(Heading);

        public override string Description => Title + ". " + L("PublicDoctorDescription");

        public override bool IsIndexable => List.IsIndexable;

        public override string StructuredData => ListData();

        public IEnumerable<PublicListItemDto> OtherPlaces => List.Places.Where(p => p.Id != List.Place?.Id);

        public string PathOfPlace(PublicListItemDto place)
        {
            return PublicSiteAddress.ListPath(Language, List.Specialty.Slug, place?.Slug);
        }

        /// <summary>Never the address that was asked for, which can have an old name.</summary>
        protected override string Path(string language, int number)
        {
            return PublicSiteAddress.ListPath(language, List.Specialty.Slug, List.Place?.Slug)
                + WithNumber(new QueryString(), number).ToUriComponent();
        }

        public async Task<IActionResult> OnGetAsync(string specialty, string place)
        {
            var specialtyId = PublicSiteAddress.IdOfListSlug(specialty);
            var placeId = PublicSiteAddress.IdOfListSlug(place);
            if (!ReadNumber() || specialtyId == null || (place != null && placeId == null))
            {
                return NotFound();
            }

            List = await _directory.FindListAsync(specialtyId.Value, placeId, Number);
            if (List == null || (Number > 1 && List.Result.Doctors.Count == 0))
            {
                return NotFound();
            }

            Result = List.Result;
            return List.Specialty.Slug == specialty && List.Place?.Slug == place
                ? (IActionResult)Page()
                : RedirectPermanent(PathIn(Language));
        }
    }
}

using Abp.Application.Services;
using Nabda.Configuration.Dto;
using Nabda.PublicPages.Dto;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nabda.PublicPages;

public interface IPublicDirectoryAppService : IApplicationService
{
    Task<PublicDirectoryDto> GetAsync();

    Task<PublicSearchResultDto> SearchAsync(PublicSearchInput input);

    /// <param name="placeId">A markaz. Null for all places.</param>
    /// <returns>Null if there is no such specialty or markaz.</returns>
    Task<PublicDoctorListDto> FindListAsync(int specialtyId, int? placeId, int page);

    /// <summary>The lists with enough doctors for search engines.</summary>
    Task<List<PublicListPageDto>> GetListPagesAsync();

    /// <summary>For the footer of every page.</summary>
    Task<ContactLinksDto> GetContactLinksAsync();
}

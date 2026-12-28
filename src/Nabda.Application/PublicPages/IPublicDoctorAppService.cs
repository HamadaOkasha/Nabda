using Abp.Application.Services;
using Nabda.Files;
using Nabda.PublicPages.Dto;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nabda.PublicPages;

public interface IPublicDoctorAppService : IApplicationService
{
    /// <returns>Null if there is no such page, for whatever reason.</returns>
    Task<PublicDoctorDto> FindAsync(string slug);

    /// <returns>Null unless it is the current photo of a doctor who has a page. The caller disposes the content.</returns>
    Task<StoredFileDownload> FindPhotoAsync(Guid id);

    /// <returns>False if there is no such page.</returns>
    Task<bool> ReportAsync(string slug, PageReportReason reason, string details);

    /// <summary>The links of all pages.</summary>
    Task<List<string>> GetSlugsAsync();
}

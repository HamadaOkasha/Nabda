using Abp.AspNetCore.Mvc.Authorization;
using Abp.Runtime.Session;
using Microsoft.AspNetCore.Mvc;
using Nabda.Files;
using System;
using System.Threading.Tasks;

namespace Nabda.Controllers
{
    [AbpMvcAuthorize]
    [Route("api/files")]
    public class FilesController : NabdaControllerBase
    {
        private readonly StoredFileManager _storedFileManager;

        public FilesController(StoredFileManager storedFileManager)
        {
            _storedFileManager = storedFileManager;
        }

        [HttpGet("{id:guid}")]
        public async Task<IActionResult> Get(Guid id)
        {
            var download = await _storedFileManager.OpenForDownloadAsync(id, AbpSession.GetUserId(), AbpSession.TenantId);
            if (download == null)
            {
                return NotFound();
            }

            Response.Headers["X-Content-Type-Options"] = "nosniff";
            Response.Headers["Cache-Control"] = "private, no-store";

            // A file name makes this an attachment
            return File(download.Content, download.ContentType, download.FileName);
        }
    }
}

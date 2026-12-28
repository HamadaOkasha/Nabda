using Abp.AspNetCore.Mvc.Authorization;
using Abp.Auditing;
using Abp.Runtime.Session;
using Abp.UI;
using Microsoft.AspNetCore.Mvc;
using Nabda.Auditing;
using Nabda.Authorization;
using Nabda.Doctors;
using Nabda.Files;
using Nabda.Medical;
using Nabda.Models;
using System.Threading.Tasks;

namespace Nabda.Controllers
{
    /// <summary>Files for the medical record of a patient of the caller's clinic.</summary>
    [AbpMvcAuthorize(PermissionNames.Clinic_Medical_Edit)]
    [DisableAuditing] // The title already tells something
    [Route("api/[controller]/[action]")]
    public class MedicalUploadController : NabdaControllerBase
    {
        // Above the largest allowed file, which StoredFileManager checks, with room for the other fields
        private const int MaxRequestBytes = 6 * 1024 * 1024;

        private readonly MedicalAttachmentManager _manager;
        private readonly MedicalPlan _plan;
        private readonly DoctorAccess _doctorAccess;
        private readonly SensitiveAccessRecorder _recorder;

        public MedicalUploadController(
            MedicalAttachmentManager manager,
            MedicalPlan plan,
            DoctorAccess doctorAccess,
            SensitiveAccessRecorder recorder)
        {
            _manager = manager;
            _plan = plan;
            _doctorAccess = doctorAccess;
            _recorder = recorder;
        }

        /// <returns>The ID of the attachment.</returns>
        [HttpPost]
        [RequestSizeLimit(MaxRequestBytes)]
        public async Task<long> Attachment([FromForm] UploadMedicalAttachmentModel model)
        {
            var doctorId = await _doctorAccess.CheckForWorkAsync(PermissionNames.Clinic_Medical_Edit);
            await _plan.RequireAttachmentsAsync();
            if (model.File == null)
            {
                throw new UserFriendlyException(L("FileIsEmpty"));
            }

            var owner = new StoredFileOwner
            {
                TenantId = AbpSession.GetTenantId(), OwnerDoctorId = doctorId, UploadedBy = AbpSession.GetUserId()
            };
            using (var content = model.File.OpenReadStream())
            {
                var attachment = await _manager.AddAsync(owner, model.PatientId, model.VisitId, model.Title, content);
                await _recorder.RecordAsync(nameof(MedicalAttachment), attachment.Id, SensitiveAccessLog.Update);

                return attachment.Id;
            }
        }
    }
}

using Abp.AspNetCore.Mvc.Authorization;
using Abp.Auditing;
using Abp.Domain.Uow;
using Abp.Runtime.Session;
using Abp.UI;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Nabda.Doctors;
using Nabda.Doctors.Dto;
using Nabda.Models;
using Nabda.Subscriptions;
using System;
using System.Threading.Tasks;

namespace Nabda.Controllers
{
    /// <summary>The signed-in doctor's uploads. The files are multipart forms, so this is not an app service.</summary>
    [AbpMvcAuthorize]
    [DisableAuditing] // Document numbers
    [Route("api/[controller]/[action]")]
    public class DoctorUploadController : NabdaControllerBase
    {
        // Above the largest allowed file, which StoredFileManager checks, with room for the other fields
        private const int MaxRequestBytes = 6 * 1024 * 1024;

        private readonly DoctorDocumentManager _documentManager;
        private readonly PaymentRequestManager _paymentRequestManager;

        public DoctorUploadController(
            DoctorDocumentManager documentManager, PaymentRequestManager paymentRequestManager)
        {
            _documentManager = documentManager;
            _paymentRequestManager = paymentRequestManager;
        }

        [HttpPost]
        [UnitOfWork(IsDisabled = true)]
        [RequestSizeLimit(MaxRequestBytes)]
        public async Task<DoctorDocumentDto> Document([FromForm] UploadDoctorDocumentModel model)
        {
            using (var content = Open(model.File))
            {
                var document = await _documentManager.UploadAsync(
                    AbpSession.GetUserId(), model.Type, content, model.Number, model.ExpiryDate);

                return DoctorDocumentDto.From(document);
            }
        }

        /// <summary>A transfer for a plan, with its receipt. An employee confirms it before anything opens.</summary>
        [HttpPost]
        [UnitOfWork(IsDisabled = true)]
        [RequestSizeLimit(MaxRequestBytes)]
        public async Task PaymentReceipt([FromForm] UploadPaymentReceiptModel model)
        {
            using (var content = Open(model.File))
            {
                await _paymentRequestManager.SendAsync(
                    AbpSession.GetUserId(),
                    model.PlanId,
                    new PaymentDetails(
                        model.Months, model.Method, model.ReferenceNumber, model.Amount, model.PaidOn.Value, null),
                    content);
            }
        }

        /// <returns>The ID of the stored photo.</returns>
        [HttpPost]
        [UnitOfWork(IsDisabled = true)]
        [RequestSizeLimit(MaxRequestBytes)]
        public async Task<Guid> Photo(IFormFile file)
        {
            using (var content = Open(file))
            {
                return await _documentManager.SetPhotoAsync(AbpSession.GetUserId(), content);
            }
        }

        private System.IO.Stream Open(IFormFile file)
        {
            if (file == null)
            {
                throw new UserFriendlyException(L("FileIsEmpty"));
            }

            return file.OpenReadStream();
        }
    }
}

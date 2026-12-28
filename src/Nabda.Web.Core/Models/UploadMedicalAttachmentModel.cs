using Microsoft.AspNetCore.Http;
using Nabda.Medical;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Models
{
    public class UploadMedicalAttachmentModel
    {
        [Range(1, long.MaxValue)]
        public long PatientId { get; set; }

        /// <summary>Null if it belongs to no visit.</summary>
        public long? VisitId { get; set; }

        [Required]
        [StringLength(MedicalAttachment.MaxTitleLength)]
        public string Title { get; set; }

        public IFormFile File { get; set; }
    }
}

using Microsoft.AspNetCore.Http;
using Nabda.Doctors;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Models
{
    public class UploadDoctorDocumentModel
    {
        public DocumentType Type { get; set; }

        [StringLength(DoctorDocument.MaxNumberLength)]
        public string Number { get; set; }

        public DateOnly? ExpiryDate { get; set; }

        public IFormFile File { get; set; }
    }
}

using Microsoft.AspNetCore.Http;
using Nabda.Doctors;
using System;

namespace Nabda.Models
{
    public class UploadDoctorDocumentModel
    {
        public DocumentType Type { get; set; }

        public string Number { get; set; }

        public DateOnly? ExpiryDate { get; set; }

        public IFormFile File { get; set; }
    }
}

using System;

namespace Nabda.Doctors.Dto;

public class DoctorDocumentDto
{
    public DocumentType Type { get; set; }

    /// <summary>Downloaded from /api/files.</summary>
    public Guid FileId { get; set; }

    public string Number { get; set; }

    public DateOnly? ExpiryDate { get; set; }

    public DocumentStatus Status { get; set; }

    public string RejectReason { get; set; }

    public static DoctorDocumentDto From(DoctorDocument document)
    {
        return new DoctorDocumentDto
        {
            Type = document.Type,
            FileId = document.FileId,
            Number = document.Number,
            ExpiryDate = document.ExpiryDate,
            Status = document.Status,
            RejectReason = document.RejectReason
        };
    }
}

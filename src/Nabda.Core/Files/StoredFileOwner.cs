namespace Nabda.Files;

/// <summary>Who a new file belongs to and who uploaded it. The caller fills this in from trusted data.</summary>
public class StoredFileOwner
{
    public int? TenantId { get; set; }

    public int? OwnerDoctorId { get; set; }

    public long? UploadedBy { get; set; }
}

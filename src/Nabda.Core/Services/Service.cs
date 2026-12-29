using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Services;

public enum ServiceType : byte
{
    Consultation = 1,
    MedicalService = 2,
    Procedure = 3
}

public enum PaymentPolicy : byte
{
    AtClinic = 0,
    Deposit = 1,
    Full = 2
}

public class Service : FullAuditedEntity, IHasOwnerDoctor
{
    public const int MaxNameLength = 128;
    public const int MaxDescriptionLength = 2000;
    public const int MinDurationMinutes = 5;
    public const int MaxDurationMinutes = 480;
    public const int MaxBufferMinutes = 120;
    public const int MaxPrice = 1_000_000;

    public int? TenantId { get; set; }

    public int OwnerDoctorId { get; set; }

    [Required]
    [StringLength(MaxNameLength)]
    public string NameAr { get; set; }

    [StringLength(MaxNameLength)]
    public string NameEn { get; set; }

    [StringLength(MaxDescriptionLength)]
    public string Description { get; set; }

    public ServiceType Type { get; set; }

    /// <summary>Egyptian pounds.</summary>
    public decimal Price { get; set; }

    public int DurationMinutes { get; set; }

    /// <summary>Free time kept after each appointment.</summary>
    public int BufferMinutes { get; set; }

    public PaymentPolicy PaymentPolicy { get; set; }

    /// <summary>At most <see cref="Price"/>.</summary>
    public decimal? DepositAmount { get; set; }

    public bool NeedsApproval { get; set; }

    public bool BookingEnabled { get; set; } = true;

    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Whether patients can book it themselves. A procedure is booked by the clinic only, after a consultation. For one
    /// that is booked already, <see cref="BookingEnabled"/> still says whether the patient may move it.
    /// </summary>
    public bool IsBookedOnline => BookingEnabled && Type != ServiceType.Procedure;
}

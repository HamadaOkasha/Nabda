using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Payments;

/// <summary>
/// Money that a visit costs on top of its price, such as an injection. Change it through
/// <see cref="AppointmentPaymentManager"/> only, which keeps the sum in <see cref="Bookings.Appointment.ExtraCharges"/>.
/// A mistake is voided and stays visible.
/// </summary>
public class AppointmentCharge : CreationAuditedEntity<long>, IClinicData
{
    public const int MaxDescriptionLength = 200;

    public int TenantId { get; set; }

    public long AppointmentId { get; set; }

    /// <summary>For the clinic. Patients see only the sum.</summary>
    [Required]
    [StringLength(MaxDescriptionLength)]
    public string Description { get; set; }

    /// <summary>Egyptian pounds.</summary>
    public decimal Amount { get; set; }

    public DateTime? VoidedAt { get; set; }

    public long? VoidedByUserId { get; set; }

    [StringLength(PaymentVerificationLog.MaxReasonLength)]
    public string VoidReason { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; }
}

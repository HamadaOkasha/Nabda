using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Subscriptions;

/// <summary>
/// The whole of a payment, given back to a doctor whom the final review rejected. Recorded by the staff member in
/// CreatorUserId, once for each payment. Platform data, append only.
/// </summary>
[PlatformData]
public class PlatformRefund : CreationAuditedEntity<long>, IAppendOnly
{
    public long PlatformPaymentId { get; set; }

    /// <summary>In Egyptian pounds.</summary>
    public decimal Amount { get; set; }

    public PlatformPaymentMethod Method { get; set; }

    /// <summary>Of the transfer. Null for cash.</summary>
    [StringLength(PlatformPayment.MaxReferenceNumberLength)]
    public string ReferenceNumber { get; set; }

    /// <summary>In Egypt.</summary>
    public DateOnly RefundedOn { get; set; }

    [StringLength(PlatformPayment.MaxNoteLength)]
    public string Note { get; set; }
}

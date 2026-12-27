using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Payments;

public enum PaymentAccountMethod : byte
{
    Wallet = 1,
    InstaPay = 2
}

/// <summary>Where patients of a clinic send money.</summary>
public class ClinicPaymentAccount : FullAuditedEntity, IClinicData
{
    public const int MaxAccountNumberLength = 64;
    public const int MaxAccountNameLength = 128;

    public int TenantId { get; set; }

    public PaymentAccountMethod Method { get; set; }

    [Required]
    [StringLength(MaxAccountNumberLength)]
    public string AccountNumber { get; set; }

    [Required]
    [StringLength(MaxAccountNameLength)]
    public string AccountName { get; set; }

    public bool IsActive { get; set; } = true;
}

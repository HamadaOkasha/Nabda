using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Payments;

/// <summary>How patients pay a clinic.</summary>
public enum ClinicPaymentMethod : byte
{
    /// <summary>Of any mobile company: money goes from one to another.</summary>
    Wallet = 1,
    InstaPay = 2,
    Cash = 3
}

/// <summary>Where patients of a clinic send money.</summary>
public class ClinicPaymentAccount : FullAuditedEntity, IClinicData
{
    public const int MaxAccountNumberLength = 64;
    public const int MaxAccountNameLength = 128;
    public const int MaxCount = 10;

    public int TenantId { get; set; }

    /// <summary>Never <see cref="ClinicPaymentMethod.Cash"/>.</summary>
    public ClinicPaymentMethod Method { get; set; }

    [Required]
    [StringLength(MaxAccountNumberLength)]
    public string AccountNumber { get; set; }

    [Required]
    [StringLength(MaxAccountNameLength)]
    public string AccountName { get; set; }

    public bool IsActive { get; set; } = true;
}

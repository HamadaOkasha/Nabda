using Abp.Domain.Entities;
using Abp.Domain.Entities.Auditing;
using System;
using Nabda.Data;

namespace Nabda.Otp;

/// <summary>
/// One code sent to a phone. Platform data: it belongs to no tenant. Neither the code nor the proof is
/// stored, only their hashes and the seed of the code.
/// </summary>
[PlatformData]
public class OtpCode : Entity<long>, IHasCreationTime
{
    public const int MaxPhoneLength = 13;
    public const int MaxReferenceIdLength = 64;
    public const int MaxClientIpLength = 64;
    public const int HashLength = 32;
    public const int SeedLength = 16;

    /// <summary>The reference given to the caller.</summary>
    public Guid PublicId { get; set; }

    public string Phone { get; set; }

    public OtpPurpose Purpose { get; set; }

    /// <summary>The operation the code was asked for, such as a hold. Optional.</summary>
    public string ReferenceId { get; set; }

    public byte[] CodeHash { get; set; }

    /// <summary>
    /// Random. With the encryption pass phrase it gives the code again, for the SMS backup. Null if the code
    /// was not sent by WhatsApp, so that it has no backup.
    /// </summary>
    public byte[] CodeSeed { get; set; }

    /// <summary>When the one SMS backup was taken. It is taken before the send, and stays if that fails.</summary>
    public DateTime? SmsBackupAt { get; set; }

    public DateTime CreationTime { get; set; }

    public DateTime ExpiresAt { get; set; }

    public int Attempts { get; set; }

    /// <summary>When the right code was entered. The code cannot be used again.</summary>
    public DateTime? VerifiedAt { get; set; }

    public byte[] ProofHash { get; set; }

    public DateTime? ProofExpiresAt { get; set; }

    /// <summary>When the next step used the proof. It cannot be used again.</summary>
    public DateTime? ConsumedAt { get; set; }

    public DateTime? SendFailedAt { get; set; }

    public string ClientIp { get; set; }

    /// <summary>The larger IPv6 network of the address, or null for IPv4.</summary>
    public string ClientNetwork { get; set; }
}

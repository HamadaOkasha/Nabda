using Abp.Domain.Entities;
using Abp.Domain.Entities.Auditing;
using Abp.MultiTenancy;
using Abp.Timing;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Files;

/// <summary>
/// Platform data: there is no tenant filter, so every read for a user must go through <see cref="StoredFileManager"/>.
/// </summary>
[MultiTenancySide(MultiTenancySides.Host)] // Also for tenants that have their own database
public class StoredFile : Entity<Guid>, IHasCreationTime
{
    public const int MaxContentTypeLength = 64;
    public const int Sha256Length = 64;
    public const int MaxStoragePathLength = 64;

    public FileCategory Category { get; set; }

    public int? TenantId { get; set; }

    public int? OwnerDoctorId { get; set; }

    /// <summary>
    /// A user id alone is not an identity: it repeats between tenant databases. Do not grant access by it alone.
    /// </summary>
    public long? UploadedBy { get; set; }

    /// <summary>Detected from the content, never taken from the client.</summary>
    [Required]
    [StringLength(MaxContentTypeLength)]
    public string ContentType { get; set; }

    public long Size { get; set; }

    [Required]
    [StringLength(Sha256Length)]
    public string Sha256 { get; set; }

    /// <summary>Known to <see cref="IFileStore"/> only. Never sent to a client.</summary>
    [Required]
    [StringLength(MaxStoragePathLength)]
    public string StoragePath { get; set; }

    public DateTime CreationTime { get; set; } = Clock.Now;
}

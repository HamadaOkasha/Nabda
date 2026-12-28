using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System;
using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;

namespace Nabda.Offline;

public enum DeviceStatus : byte
{
    /// <summary>Waits for the doctor.</summary>
    Pending = 0,
    Approved = 1,

    /// <summary>Lost, or no longer used. It deletes its data when it is next in contact.</summary>
    Revoked = 2
}

/// <summary>
/// A browser that may keep working while the clinic has no internet. It proves who it is with a key that never leaves it.
/// Change it through <see cref="DeviceManager"/> only.
/// </summary>
public class RegisteredDevice : AuditedEntity<long>, IClinicData
{
    public const int MaxNameLength = 60;
    public const int MaxPublicKeyLength = 200;
    public const int MaxCode = 99;

    /// <summary>How long a device may work with what it has downloaded.</summary>
    public static readonly TimeSpan PackageLifetime = TimeSpan.FromHours(24);

    /// <summary>A device calls every minute. One that has been silent for this long is taken for offline.</summary>
    public static readonly TimeSpan SilentAfter = TimeSpan.FromMinutes(3);

    public int TenantId { get; set; }

    public Guid PublicId { get; set; }

    [Required]
    [StringLength(MaxNameLength)]
    public string Name { get; set; }

    /// <summary>ECDSA P-256, as SubjectPublicKeyInfo in Base64.</summary>
    [Required]
    [StringLength(MaxPublicKeyLength)]
    public string PublicKey { get; set; }

    public DeviceStatus Status { get; set; }

    /// <summary>Null for all branches, such as the computer of the doctor.</summary>
    public int? BranchId { get; set; }

    /// <summary>Given with the approval and never used again: two devices must not give the same queue number.</summary>
    public int? Code { get; set; }

    /// <summary>The one device of its branch that may book offline, from the places that are kept for the clinic.</summary>
    public bool CanBook { get; set; }

    public long? ApprovedByUserId { get; set; }

    public DateTime? ApprovedAt { get; set; }

    public DateTime? RevokedAt { get; set; }

    /// <summary>When a revoked device said that it has deleted its data.</summary>
    public DateTime? WipedAt { get; set; }

    public DateTime? LastContactAt { get; set; }

    /// <summary>What was still to be sent when it was last in contact.</summary>
    public int PendingCount { get; set; }

    /// <summary>As much of <see cref="PendingCount"/> as the doctor does not want to wait for.</summary>
    public int IgnoredCount { get; set; }

    /// <summary>When it last downloaded the data to work with. Null once it has given that up.</summary>
    public DateTime? PackageIssuedAt { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; }

    /// <summary>May be working offline now, so that what is done there is not known yet.</summary>
    public static Expression<Func<RegisteredDevice, bool>> MayBeOffline(DateTime now)
    {
        var (issuedAfter, silentBefore) = (now - PackageLifetime, now - SilentAfter);

        return d => d.Status == DeviceStatus.Approved && d.PackageIssuedAt > issuedAfter && d.LastContactAt < silentBefore;
    }
}

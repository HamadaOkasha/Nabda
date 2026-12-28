using Abp.Application.Services.Dto;
using Abp.Auditing;
using Nabda.Authorization.Users;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Offline.Dto;

/// <summary>Shows that a request comes from a registered browser.</summary>
public class DeviceProofDto
{
    public Guid DeviceId { get; set; }

    /// <summary>The last one from the server.</summary>
    [Required]
    [StringLength(120)]
    public string Challenge { get; set; }

    /// <summary>ECDSA with SHA-256, 64 bytes in Base64, of "device|user|challenge". The user is 0 before signing in.</summary>
    [Required]
    [StringLength(120)]
    public string Signature { get; set; }

    internal DeviceProof ToProof() => new(DeviceId, Challenge, Signature);
}

public class ChallengeDto
{
    public string Challenge { get; set; }

    /// <summary>The clock of the server, in UTC.</summary>
    public DateTime Now { get; set; }
}

public class CheckDeviceDto : DeviceProofDto
{
    /// <summary>The browser has deleted its data.</summary>
    public bool IsWiped { get; set; }
}

public class DeviceCheckDto
{
    /// <summary>Delete everything, then say so.</summary>
    public bool MustWipe { get; set; }
}

public class RegisterDeviceDto
{
    [Required]
    [StringLength(RegisteredDevice.MaxNameLength)]
    [RegularExpression(@"^.*\S.*$")]
    public string Name { get; set; }

    [Required]
    [StringLength(RegisteredDevice.MaxPublicKeyLength)]
    public string PublicKey { get; set; }
}

public class ApproveDeviceDto : EntityDto<long>
{
    /// <summary>Null for all branches.</summary>
    public int? BranchId { get; set; }

    /// <summary>May book offline, from the places that are kept for the clinic. One device in each branch.</summary>
    public bool CanBook { get; set; }
}

public class DeviceContactDto : DeviceProofDto
{
    /// <summary>What it still has to send, of all its users.</summary>
    [Range(0, int.MaxValue)]
    public int PendingCount { get; set; }
}

/// <summary>What a browser has to know about itself.</summary>
public class DeviceStateDto : ChallengeDto
{
    public Guid DeviceId { get; set; }

    public string Name { get; set; }

    public DeviceStatus Status { get; set; }

    public int? Code { get; set; }

    public int? BranchId { get; set; }

    public bool CanBook { get; set; }
}

public class RecoverKeyDto : DeviceProofDto
{
    [Required]
    [StringLength(User.MaxPlainPasswordLength)]
    [DisableAuditing]
    public string Password { get; set; }
}

public class RecoveryKeyDto
{
    /// <summary>32 bytes in Base64.</summary>
    public string Key { get; set; }
}

/// <summary>For the doctor.</summary>
public class DeviceDto : EntityDto<long>
{
    public string Name { get; set; }

    public DeviceStatus Status { get; set; }

    public string RegisteredBy { get; set; }

    /// <summary>In UTC, like the other times.</summary>
    public DateTime RegisteredAt { get; set; }

    public int? BranchId { get; set; }

    /// <summary>Null for all branches.</summary>
    public string BranchName { get; set; }

    public bool CanBook { get; set; }

    public DateTime? LastContactAt { get; set; }

    /// <summary>What it still had to send then. It is lost if the device is revoked and nobody signs in to send it.</summary>
    public int PendingCount { get; set; }

    /// <summary>It may be working without internet now, so closing a session waits for it.</summary>
    public bool MayBeOffline { get; set; }

    public DateTime? RevokedAt { get; set; }

    public DateTime? WipedAt { get; set; }
}

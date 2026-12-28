using Abp.Domain.Entities;
using Abp.Domain.Entities.Auditing;
using Abp.Timing;
using Nabda.Data;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Offline;

public enum OfflineOperationType : byte
{
    CheckIn = 1,
    Call = 2,
    Skip = 3,
    Leave = 4,
    ReturnToWaiting = 5,
    SetUrgent = 6,
    Start = 7,
    Finish = 8,
    Book = 9,
    CashPayment = 10,
    SaveVisit = 11,

    /// <summary>The doctor read the record of a patient.</summary>
    RecordViewed = 12
}

public enum SyncResult : byte
{
    Applied = 1,

    /// <summary>The clinic's data has changed since. Someone has to decide.</summary>
    Conflict = 2,

    /// <summary>This user or device may not do it. It waits for someone who may.</summary>
    Rejected = 3
}

public enum SyncReason : byte
{
    None = 0,

    /// <summary>Applied, but it changed nothing: the patient was further along already.</summary>
    Superseded = 1,

    /// <summary>A rule of the clinic refused it. The message says which.</summary>
    Refused = 2,

    /// <summary>What it builds on was not applied.</summary>
    DependsOnConflict = 3,
    DeviceRevoked = 4,
    DeviceNotAllowed = 5,
    PermissionMissing = 6,
    TooOld = 7,
    Invalid = 8,
    NotFound = 9,

    /// <summary>An error that is in the log.</summary>
    Failed = 10
}

/// <summary>
/// The answer to one thing that was done offline, saved together with what it changed. It makes sure that an operation
/// that is sent again is not done again.
/// </summary>
public class SyncOperation : Entity<long>, IHasCreationTime, IClinicData, IAppendOnly
{
    public const int HashLength = 32;

    public int TenantId { get; set; }

    public long DeviceId { get; set; }

    public long UserId { get; set; }

    /// <summary>Chosen by the device.</summary>
    public Guid ClientOperationId { get; set; }

    public int Sequence { get; set; }

    public OfflineOperationType Type { get; set; }

    /// <summary>When it was done, as it counts.</summary>
    public DateTime ExecutedAt { get; set; }

    [Required]
    [MaxLength(HashLength)]
    public byte[] PayloadHash { get; set; }

    public SyncResult Result { get; set; }

    public SyncReason Reason { get; set; }

    /// <summary>For a booking: the new appointment.</summary>
    public long? AppointmentId { get; set; }

    /// <summary>When it arrived.</summary>
    public DateTime CreationTime { get; set; } = Clock.Now;
}

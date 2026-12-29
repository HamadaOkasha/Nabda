using Abp.Domain.Entities;
using Abp.Domain.Entities.Auditing;
using Abp.Timing;
using Nabda.Data;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Offline;

public enum SyncConflictStatus : byte
{
    Open = 0,
    Applied = 1,
    Dismissed = 2
}

/// <summary>Something that was done offline and could not be applied. It stays until someone decides about it.</summary>
public class SyncConflict : Entity<long>, IHasCreationTime, IClinicData
{
    public const int MaxMessageLength = 500;
    public const int MaxNoteLength = 300;

    public int TenantId { get; set; }

    public long SyncOperationId { get; set; }

    /// <summary>For the doctor only.</summary>
    public bool IsMedical { get; set; }

    /// <summary>Why, in the language of the user who sent it. Null where <see cref="SyncOperation.Reason"/> says it.</summary>
    [StringLength(MaxMessageLength)]
    public string Message { get; set; }

    /// <summary>What it is about. After the patient was admitted anyway: the new appointment.</summary>
    public long? AppointmentId { get; set; }

    /// <summary>The <see cref="SyncOperation.ClientOperationId"/> of the offline booking it is about.</summary>
    public Guid? BookingOperationId { get; set; }

    /// <summary>What was done. Null once it has been applied: then it is where it belongs.</summary>
    public string PayloadJson { get; set; }

    public SyncConflictStatus Status { get; set; }

    public long? ResolvedByUserId { get; set; }

    public DateTime? ResolvedAt { get; set; }

    [StringLength(MaxNoteLength)]
    public string Note { get; set; }

    public DateTime CreationTime { get; set; } = Clock.Now;

    [Timestamp]
    public byte[] RowVersion { get; set; }
}

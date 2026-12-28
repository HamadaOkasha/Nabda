using Abp.Domain.Entities.Auditing;
using Nabda.Bookings;
using Nabda.Data;
using System;
using System.ComponentModel.DataAnnotations;
using System.Globalization;

namespace Nabda.Queue;

public enum QueueStatus : byte
{
    Waiting = 0,
    Called = 1,
    InConsultation = 2,
    Completed = 3,

    /// <summary>Did not answer the call. Called once more after others.</summary>
    Skipped = 4,

    /// <summary>Went away before the visit.</summary>
    Left = 5
}

/// <summary>
/// A patient who has come for their appointment. The appointment says what was agreed, this says what happens in the
/// branch on the day. Change it through <see cref="QueueManager"/> only, which keeps the history.
/// </summary>
public class QueueEntry : AuditedEntity<long>, IClinicData
{
    public const int MaxUrgentReasonLength = 200;

    public int TenantId { get; set; }

    public long AppointmentId { get; set; }

    public int BranchId { get; set; }

    public int ScheduleSessionId { get; set; }

    /// <summary>The day the session starts, as <see cref="BookedSlot.SessionDate"/>.</summary>
    public DateOnly QueueDate { get; set; }

    /// <summary>Counts from 1 in each session and day. The only thing a waiting room screen may show.</summary>
    public int QueueNumber { get; set; }

    /// <summary>
    /// The number that the patient got from a device without internet: its <see cref="Offline.RegisteredDevice.Code"/>
    /// and three digits. It is the one they know, so it is shown instead.
    /// </summary>
    public int? OfflineNumber { get; set; }

    public QueueStatus Status { get; set; }

    public DateTime CheckInTime { get; set; }

    public DateTime? CalledTime { get; set; }

    public DateTime? SkippedTime { get; set; }

    public DateTime? StartTime { get; set; }

    /// <summary>When the visit ended, or when they left without one.</summary>
    public DateTime? EndTime { get; set; }

    public bool IsUrgent { get; set; }

    [StringLength(MaxUrgentReasonLength)]
    public string UrgentReason { get; set; }

    public int SkipCount { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; }

    /// <summary>What to call the patient by.</summary>
    public string DisplayNumber => OfflineNumber == null
        ? QueueNumber.ToString(CultureInfo.InvariantCulture)
        : string.Create(CultureInfo.InvariantCulture, $"F{OfflineNumber}");

    /// <summary>False if the appointment has moved since they left.</summary>
    public bool IsFor(int sessionId, DateOnly date) => ScheduleSessionId == sessionId && QueueDate == date;

    /// <summary>Still in the clinic, so the appointment cannot be cancelled or moved.</summary>
    public bool IsPresent => Status is QueueStatus.Waiting or QueueStatus.Called or QueueStatus.InConsultation
        or QueueStatus.Skipped;
}

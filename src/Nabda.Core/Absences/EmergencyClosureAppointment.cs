using Abp.Domain.Entities.Auditing;
using Nabda.Bookings;
using Nabda.Data;
using System;

namespace Nabda.Absences;

public enum AbsenceOutcome : byte
{
    /// <summary>To another time with the same doctor.</summary>
    Moved = 1,

    /// <summary>The patient wants no other time. What they paid is given back.</summary>
    RefundAsked = 2,

    CancelledByClinic = 3,

    /// <summary>The doctor is there after all, so the appointment has its old time again.</summary>
    Restored = 4
}

/// <summary>
/// One appointment that an absence took the time of: where it was, whether the patient knows, and what became of it.
/// It is open until <see cref="Outcome"/> is set, and an appointment has at most one that is open.
/// </summary>
public class EmergencyClosureAppointment : CreationAuditedEntity<long>, IClinicData
{
    public int TenantId { get; set; }

    public int EventId { get; set; }

    public long AppointmentId { get; set; }

    /// <summary>What the appointment goes back to with a new time: it may still wait for the clinic or its deposit.</summary>
    public AppointmentStatus ResumeStatus { get; set; }

    public int OldBranchId { get; set; }

    public DateOnly OldDate { get; set; }

    /// <summary>Null for an appointment without a time of its own.</summary>
    public TimeOnly? OldStartTime { get; set; }

    /// <summary>When a message told the patient.</summary>
    public DateTime? NotifiedAt { get; set; }

    /// <summary>When the clinic told them itself.</summary>
    public DateTime? ContactedAt { get; set; }

    public long? ContactedByUserId { get; set; }

    public AbsenceOutcome? Outcome { get; set; }

    public DateTime? DecidedAt { get; set; }

    public AppointmentActor? DecidedBy { get; set; }

    /// <summary>Of the clinic. Null if the patient decided.</summary>
    public long? DecidedByUserId { get; set; }

    public int? NewBranchId { get; set; }

    public DateOnly? NewDate { get; set; }

    public TimeOnly? NewStartTime { get; set; }
}

/// <summary>A time that was suggested to the patient instead.</summary>
public class EmergencyRescheduleOffer : CreationAuditedEntity<long>, IClinicData, IAppendOnly
{
    public int TenantId { get; set; }

    public long ClosureAppointmentId { get; set; }

    public int BranchId { get; set; }

    public int ScheduleSessionId { get; set; }

    public DateOnly SessionDate { get; set; }

    public DateOnly Date { get; set; }

    /// <summary>Null for a session that is booked without times.</summary>
    public TimeOnly? StartTime { get; set; }
}

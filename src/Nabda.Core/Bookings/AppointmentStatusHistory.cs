using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Bookings;

public enum AppointmentAction : byte
{
    Created = 1,
    StatusChanged = 2,
    Rescheduled = 3
}

public enum AppointmentActor : byte
{
    Patient = 1,
    Staff = 2,
    System = 3
}

/// <summary>
/// One change of an appointment, never edited. Who is <see cref="ActorType"/> and, for a signed-in user,
/// <c>CreatorUserId</c>; when is <c>CreationTime</c>.
/// </summary>
public class AppointmentStatusHistory : CreationAuditedEntity<long>, IClinicData
{
    public const int MaxReasonLength = 500;

    public int TenantId { get; set; }

    public long AppointmentId { get; set; }

    public AppointmentAction Action { get; set; }

    /// <summary>Null when the appointment was created.</summary>
    public AppointmentStatus? FromStatus { get; set; }

    public AppointmentStatus ToStatus { get; set; }

    /// <summary>The start times, in UTC, of a rescheduling.</summary>
    public DateTime? OldStart { get; set; }

    public DateTime? NewStart { get; set; }

    [StringLength(MaxReasonLength)]
    public string Reason { get; set; }

    public AppointmentActor ActorType { get; set; }
}

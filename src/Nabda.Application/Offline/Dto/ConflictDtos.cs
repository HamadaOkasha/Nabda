using Abp.Application.Services.Dto;
using Abp.Auditing;
using Abp.Authorization.Users;
using Nabda.Bookings;
using Nabda.Bookings.Dto;
using Nabda.Dto;
using Nabda.Medical.Dto;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Offline.Dto;

public class GetSyncConflictsDto : PagedRequestDto
{
    /// <summary>Those that have been decided, instead of those that wait.</summary>
    public bool IsClosed { get; set; }
}

public class SyncConflictDto : EntityDto<long>
{
    public OfflineOperationType Type { get; set; }

    public SyncResult Result { get; set; }

    public SyncReason Reason { get; set; }

    public string Message { get; set; }

    /// <summary>When it was done. In UTC, like the other times.</summary>
    public DateTime ExecutedAt { get; set; }

    public string UserName { get; set; }

    public string DeviceName { get; set; }

    public long? AppointmentId { get; set; }

    public string AppointmentNumber { get; set; }

    public string PatientName { get; set; }

    public SyncConflictStatus Status { get; set; }

    public DateTime? ResolvedAt { get; set; }

    public string ResolvedBy { get; set; }

    public string Note { get; set; }

    /// <summary>This user may decide about it.</summary>
    public bool CanResolve { get; set; }
}

public class SyncConflictDetailsDto : SyncConflictDto
{
    /// <summary>As it is on the server now.</summary>
    public AppointmentStatus? AppointmentStatus { get; set; }

    public DateOnly? AppointmentDate { get; set; }

    public TimeOnly? AppointmentTime { get; set; }

    /// <summary>The patient came to a session that their appointment is not in any more: they can be seen without a time.</summary>
    public bool CanAdmit { get; set; }

    public decimal? Amount { get; set; }

    public string UrgentReason { get; set; }

    /// <summary>What was booked offline. The phone is left out without the permission to see patients.</summary>
    public AppointmentRequestDto Booking { get; set; }

    /// <summary>What the doctor wrote offline.</summary>
    public OfflineVisitDto Visit { get; set; }

    /// <summary>What counts on the server now. Null if nothing has been written there.</summary>
    public MedicalVisitDto ServerVisit { get; set; }
}

public enum VisitChoice : byte
{
    /// <summary>What was written offline.</summary>
    Offline = 1,

    /// <summary>What is on the server.</summary>
    Server = 2,

    /// <summary>A text that the doctor made of both.</summary>
    Merged = 3
}

public class ApplySyncConflictDto : EntityDto<long>
{
    /// <summary>For a booking whose place is taken: the other one.</summary>
    public ApplyPlaceDto Place { get; set; }

    /// <summary>For a booking that was refused because of its phone number: the right one. Empty keeps it.</summary>
    [StringLength(AbpUserBase.MaxPhoneNumberLength)]
    [DisableAuditing]
    public string PhoneNumber { get; set; }

    /// <summary>For notes of a visit that has others by now. Both are kept in the history whatever is chosen.</summary>
    [EnumDataType(typeof(VisitChoice))]
    public VisitChoice? VisitChoice { get; set; }

    /// <summary>With the version on the server that the doctor had on the screen, and the text if it was merged.</summary>
    [DisableAuditing]
    public OfflineVisitDto Visit { get; set; }
}

public class ApplyPlaceDto
{
    public int ScheduleSessionId { get; set; }

    public DateOnly SessionDate { get; set; }

    /// <summary>In UTC. Null in a session without times, and for someone who came without one.</summary>
    public DateTime? StartUtc { get; set; }
}

public class DismissSyncConflictDto : EntityDto<long>
{
    [Required]
    [StringLength(SyncConflict.MaxNoteLength)]
    [RegularExpression(@"^[\s\S]*\S[\s\S]*$")]
    public string Note { get; set; }
}

public class ConflictsAppliedDto
{
    public int Applied { get; set; }

    /// <summary>Why the next one could not be applied. It is still open. Null if all were, or need someone else.</summary>
    public string Message { get; set; }
}

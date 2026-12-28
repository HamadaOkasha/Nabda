using Nabda.Bookings;
using Nabda.Bookings.Dto;
using Nabda.Medical.Dto;
using Nabda.Queue.Dto;
using Nabda.Scheduling;
using Nabda.Services.Dto;
using System;
using System.Collections.Generic;

namespace Nabda.Offline.Dto;

/// <summary>What a device needs to go on without internet: today and the seven days after it.</summary>
public class OfflinePackageDto
{
    /// <summary>In UTC. The device may use it for 24 hours.</summary>
    public DateTime IssuedAt { get; set; }

    public DateOnly Today { get; set; }

    public int LateAfterMinutes { get; set; }

    /// <summary>What the user may do offline. It is checked again when the work arrives.</summary>
    public List<string> Permissions { get; set; }

    public List<OfflineSessionDto> Sessions { get; set; }

    public List<OfflineAppointmentDto> Appointments { get; set; }

    /// <summary>Null, like the places and the consent, for a device or user that may not book offline.</summary>
    public List<OfflineServiceDto> Services { get; set; }

    /// <summary>The free ones that are kept for the clinic.</summary>
    public List<OfflinePlaceDto> Places { get; set; }

    public PatientConsentDto Consent { get; set; }

    /// <summary>Of the patients of today, for the doctor only. Null for everyone else.</summary>
    public List<OfflineRecordDto> Records { get; set; }
}

public class OfflineSessionDto
{
    public int ScheduleSessionId { get; set; }

    /// <summary>The day it starts.</summary>
    public DateOnly Date { get; set; }

    public int BranchId { get; set; }

    public string BranchName { get; set; }

    public TimeOnly StartTime { get; set; }

    public TimeOnly EndTime { get; set; }

    /// <summary>In UTC.</summary>
    public DateTime EndUtc { get; set; }

    public ScheduleMode Mode { get; set; }

    /// <summary>The queue is worked on now.</summary>
    public bool IsToday { get; set; }

    /// <summary>
    /// How many places of the clinic are left. In a session with times someone without one takes such a place too.
    /// </summary>
    public int FreePlaces { get; set; }
}

public class OfflineAppointmentDto : QueueItemDto
{
    public long PatientId { get; set; }

    /// <summary>Null without the permission to see patients.</summary>
    public string PatientPhone { get; set; }

    public int ScheduleSessionId { get; set; }

    public DateOnly SessionDate { get; set; }

    /// <summary>The day of its time, which is the day after for a session that runs past midnight.</summary>
    public DateOnly Date { get; set; }

    /// <summary>In UTC.</summary>
    public DateTime? StartUtc { get; set; }

    /// <summary>Null, like what is paid, without the permission to see payments.</summary>
    public decimal? Price { get; set; }

    public decimal? Paid { get; set; }

    /// <summary>The last day that can be advised for a follow-up. Of today and for the doctor only.</summary>
    public DateOnly? LastFollowUpDate { get; set; }
}

public class OfflineServiceDto
{
    public int Id { get; set; }

    public string NameAr { get; set; }

    public string NameEn { get; set; }

    public decimal Price { get; set; }

    public ProcedureRequirementDto Requirements { get; set; }

    public List<int> BranchIds { get; set; }

    /// <summary>The sessions whose places it can take, and those where someone can come without a time.</summary>
    public List<int> ScheduleSessionIds { get; set; }
}

public class OfflinePlaceDto
{
    public int ServiceId { get; set; }

    public int ScheduleSessionId { get; set; }

    public DateOnly SessionDate { get; set; }

    public DateOnly Date { get; set; }

    /// <summary>Null in a session without times.</summary>
    public TimeOnly? StartTime { get; set; }

    /// <summary>In UTC.</summary>
    public DateTime? StartUtc { get; set; }

    /// <summary>Two places overlap if one starts before the other gets here.</summary>
    public DateTime? BlockedUntilUtc { get; set; }
}

/// <summary>The short form of a medical record: as it is now, with the last visits.</summary>
public class OfflineRecordDto : MedicalRecordTextDto
{
    public long PatientId { get; set; }

    /// <summary>The last ones first, with that of today if it has been written already.</summary>
    public List<MedicalVisitDto> Visits { get; set; }
}

using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using Nabda.Timing;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Privacy;

/// <summary>
/// A leak or loss of personal data. The data protection centre must hear of it within 72 hours, and the people within 3
/// working days after that. Platform data.
/// </summary>
[PlatformData]
public class DataBreachIncident : AuditedEntity
{
    public const int HoursToTellAuthority = 72;
    public const int WorkingDaysToTellPeople = 3;
    public const int MaxTextLength = 2000;

    /// <summary>When Nabda learned of it.</summary>
    public DateTime DiscoveredAt { get; set; }

    [Required]
    [StringLength(MaxTextLength)]
    public string Description { get; set; }

    /// <summary>Null while nobody knows.</summary>
    public int? AffectedPeople { get; set; }

    [StringLength(MaxTextLength)]
    public string Measures { get; set; }

    public DateTime? AuthorityToldAt { get; set; }

    public DateTime? PeopleToldAt { get; set; }

    public DateTime? ClosedAt { get; set; }

    public DateTime AuthorityDueAt => DateTime.SpecifyKind(DiscoveredAt, DateTimeKind.Utc).AddHours(HoursToTellAuthority);

    /// <summary>In Egypt. Null until the centre has been told.</summary>
    public DateOnly? PeopleDueOn => AuthorityToldAt == null
        ? null
        : WorkingDays.Add(EgyptTime.Today(AuthorityToldAt.Value), WorkingDaysToTellPeople);
}

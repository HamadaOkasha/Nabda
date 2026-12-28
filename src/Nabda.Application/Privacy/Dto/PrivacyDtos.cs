using Abp.Application.Services.Dto;
using Abp.Auditing;
using Nabda.Dto;
using Nabda.Patients;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Privacy.Dto;

public class PersonalDataRequestDto : EntityDto<long>
{
    public DateTime CreationTime { get; set; }

    public string FullName { get; set; }

    public string PhoneNumber { get; set; }

    /// <summary>They have proven the phone. Otherwise an employee wrote it down.</summary>
    public bool IsFromAccount { get; set; }

    public PersonalDataRequestKind Kind { get; set; }

    public string Details { get; set; }

    /// <summary>The last day to answer, in Egypt.</summary>
    public DateOnly DueOn { get; set; }

    public bool IsLate { get; set; }

    public DateTime? ClosedAt { get; set; }

    public string Answer { get; set; }
}

public class GetPersonalDataRequestsInput : PagedRequestDto
{
    public bool Closed { get; set; }
}

public class CreatePersonalDataRequestInput
{
    [Required]
    [StringLength(Patient.MaxNameLength)]
    [DisableAuditing]
    public string FullName { get; set; }

    [Required]
    [StringLength(20)]
    [DisableAuditing]
    public string PhoneNumber { get; set; }

    [EnumDataType(typeof(PersonalDataRequestKind))]
    public PersonalDataRequestKind Kind { get; set; }

    [StringLength(PersonalDataRequest.MaxDetailsLength)]
    [DisableAuditing]
    public string Details { get; set; }
}

public class ClosePersonalDataRequestInput : EntityDto<long>
{
    [Required]
    [StringLength(PersonalDataRequest.MaxAnswerLength)]
    [DisableAuditing]
    public string Answer { get; set; }
}

public class DataBreachDto : EntityDto
{
    public DateTime DiscoveredAt { get; set; }

    public string Description { get; set; }

    public int? AffectedPeople { get; set; }

    public string Measures { get; set; }

    public DateTime AuthorityDueAt { get; set; }

    public DateTime? AuthorityToldAt { get; set; }

    /// <summary>In Egypt. Null until the authority has been told.</summary>
    public DateOnly? PeopleDueOn { get; set; }

    public DateTime? PeopleToldAt { get; set; }

    public DateTime? ClosedAt { get; set; }
}

public class SaveDataBreachInput : EntityDto
{
    public DateTime DiscoveredAt { get; set; }

    [Required]
    [StringLength(DataBreachIncident.MaxTextLength)]
    [DisableAuditing]
    public string Description { get; set; }

    [Range(0, 100_000_000)]
    public int? AffectedPeople { get; set; }

    [StringLength(DataBreachIncident.MaxTextLength)]
    [DisableAuditing]
    public string Measures { get; set; }

    public DateTime? AuthorityToldAt { get; set; }

    public DateTime? PeopleToldAt { get; set; }

    public bool IsClosed { get; set; }
}

public class GetDataBreachesInput : PagedRequestDto
{
}

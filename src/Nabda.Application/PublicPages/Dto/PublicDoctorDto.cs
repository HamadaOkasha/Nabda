using Nabda.Doctors;
using Nabda.Services.Dto;
using System;
using System.Collections.Generic;

namespace Nabda.PublicPages.Dto;

/// <summary>
/// All that a visitor may know about a doctor, in the language of the request. Never the doctor's own phone number,
/// email address, licence number or documents, and never why a clinic is closed.
/// </summary>
public class PublicDoctorDto
{
    /// <summary>The current one: another than what was asked for means that the link has changed.</summary>
    public string Slug { get; set; }

    public string Name { get; set; }

    public string Specialty { get; set; }

    /// <summary>Only after the final review.</summary>
    public DoctorTitle? Title { get; set; }

    /// <summary>False: the licence was reviewed, and the final review is not finished.</summary>
    public bool IsApproved { get; set; }

    public int? YearsOfExperience { get; set; }

    public string Qualifications { get; set; }

    public string Bio { get; set; }

    public Guid? PhotoId { get; set; }

    public PublicBookingState BookingState { get; set; }

    public List<PublicBranchDto> Branches { get; set; }

    public List<PublicServiceDto> Services { get; set; }
}

public class PublicBranchDto
{
    public int Id { get; set; }

    public string Name { get; set; }

    public string Address { get; set; }

    /// <summary>From the smallest unit up to the governorate.</summary>
    public List<string> Places { get; set; }

    public string Phone { get; set; }

    public decimal? Latitude { get; set; }

    public decimal? Longitude { get; set; }

    /// <summary>Of a usual week, from Saturday.</summary>
    public List<PublicHoursDto> Hours { get; set; }
}

public class PublicHoursDto
{
    public DayOfWeek Day { get; set; }

    public TimeOnly From { get; set; }

    /// <summary>Earlier than <see cref="From"/> means the next day.</summary>
    public TimeOnly To { get; set; }
}

public class PublicServiceDto
{
    public int Id { get; set; }

    /// <summary>Where it is offered, of the branches on the page.</summary>
    public List<int> BranchIds { get; set; }

    /// <summary>Whether visitors can book it themselves.</summary>
    public bool CanBook { get; set; }

    /// <summary>A procedure: the clinic books it, after a consultation.</summary>
    public bool NeedsConsultation { get; set; }

    public string Name { get; set; }

    public string Description { get; set; }

    /// <summary>Egyptian pounds.</summary>
    public decimal Price { get; set; }

    /// <summary>What has to be transferred to book it. Zero for payment at the clinic.</summary>
    public decimal DepositDue { get; set; }

    public int DurationMinutes { get; set; }

    /// <summary>Null if it asks nothing of the patient.</summary>
    public ProcedureRequirementDto Requirements { get; set; }

    /// <summary>Null if every branch on the page has it.</summary>
    public List<string> OnlyInBranches { get; set; }
}

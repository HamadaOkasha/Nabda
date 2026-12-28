using Abp.Application.Services.Dto;
using Nabda.Bookings;
using Nabda.Services;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Nabda.FollowUps.Dto;

/// <summary>What a visit of the service gives its patient. <c>Id</c> is the service's.</summary>
public class FollowUpPolicyDto : EntityDto
{
    public bool IsEnabled { get; set; }

    [Range(1, FollowUpPolicy.MaxFollowUps)]
    public int MaxCount { get; set; } = 1;

    [Range(1, FollowUpPolicy.MaxValidityDays)]
    public int ValidityDays { get; set; } = 14;

    /// <summary>Egyptian pounds. Zero for free.</summary>
    public decimal Price { get; set; }

    public int DurationMinutes { get; set; }

    [EnumDataType(typeof(PaymentPolicy))]
    public PaymentPolicy PaymentPolicy { get; set; }

    public decimal? DepositAmount { get; set; }

    public bool NeedsApproval { get; set; }

    public bool OnlineBookingEnabled { get; set; }

    /// <summary>None for every branch.</summary>
    [Required]
    public List<int> BranchIds { get; set; } = new();
}

public class FollowUpsDto
{
    /// <summary>The last day of a follow-up. Null if the visit gave none.</summary>
    public DateOnly? ValidUntil { get; set; }

    /// <summary>The day the doctor advised.</summary>
    public DateOnly? RecommendedOn { get; set; }

    public int MaxCount { get; set; }

    public int Remaining { get; set; }

    public bool CanBook { get; set; }

    public decimal Price { get; set; }

    public int DurationMinutes { get; set; }

    /// <summary>Where they can take place.</summary>
    public List<int> BranchIds { get; set; } = new();

    /// <summary>Those that were booked, also the cancelled ones.</summary>
    public List<BookedFollowUpDto> Items { get; set; } = new();
}

public class BookedFollowUpDto : EntityDto<long>
{
    public string Number { get; set; }

    public DateOnly Date { get; set; }

    public TimeOnly? StartTime { get; set; }

    public AppointmentStatus Status { get; set; }
}

public class BookFollowUpDto
{
    /// <summary>A new one for each booking. A request that is sent again with its key books once.</summary>
    [Required]
    public Guid? Key { get; set; }

    public long OriginalAppointmentId { get; set; }

    public int BranchId { get; set; }

    public int ScheduleSessionId { get; set; }

    [Required]
    public DateOnly? SessionDate { get; set; }

    /// <summary>As in the list of free times. Null for a walk-in and in a session without times.</summary>
    public DateTime? StartUtc { get; set; }

    /// <summary>The patient is here without an appointment.</summary>
    public bool IsWalkIn { get; set; }
}

using System.Collections.Generic;

namespace Nabda.Reports.Dto;

/// <summary>The parts that the caller may not see are null.</summary>
public class ClinicDashboardDto
{
    public ClinicDayDto Appointments { get; set; }

    /// <summary>Receipts of patients that nobody at the clinic has looked at.</summary>
    public int? WaitingReceipts { get; set; }

    public ClinicFiguresDto Figures { get; set; }
}

public class ClinicDayDto
{
    /// <summary>Today, without those that were cancelled.</summary>
    public int Today { get; set; }

    /// <summary>The clinic expects them, or they are there already.</summary>
    public int ConfirmedToday { get; set; }

    /// <summary>In the waiting room now, called or not.</summary>
    public int WaitingNow { get; set; }

    public int CompletedToday { get; set; }

    public int MissedToday { get; set; }

    public int CancelledToday { get; set; }

    /// <summary>From today on, that the clinic has to approve, or that wait for their deposit.</summary>
    public int Pending { get; set; }

    /// <summary>In the 7 days after today.</summary>
    public int NextDays { get; set; }

    /// <summary>The doctor will be away, and the clinic has not moved or cancelled them yet.</summary>
    public int WithoutDoctor { get; set; }
}

public class ClinicFiguresDto
{
    /// <summary>The prices of the visits completed today, in Egyptian pounds.</summary>
    public decimal ValueToday { get; set; }

    public decimal ValueThisMonth { get; set; }

    /// <summary>Follow-ups that took place in this month.</summary>
    public int FollowUpsThisMonth { get; set; }

    public int Patients { get; set; }

    public int NewPatientsThisMonth { get; set; }
}

public class PlatformDashboardDto
{
    /// <summary>All who registered.</summary>
    public int Doctors { get; set; }

    public int NewDoctorsThisMonth { get; set; }

    /// <summary>They sent their documents, and nobody has decided yet.</summary>
    public int WaitingForLicense { get; set; }

    /// <summary>Their page is public, and they have not paid.</summary>
    public int WithoutSubscription { get; set; }

    /// <summary>They paid, and wait for the final approval.</summary>
    public int WaitingForApproval { get; set; }

    public int ActiveSubscriptions { get; set; }

    public int EndedSubscriptions { get; set; }

    public int SuspendedDoctors { get; set; }

    /// <summary>What the clinics pay for a month like this one, in Egyptian pounds. Free time counts as nothing.</summary>
    public decimal MonthlyRevenue { get; set; }

    /// <summary>What was paid to Nabda in this month, less what was given back.</summary>
    public decimal PaidThisMonth { get; set; }

    /// <summary>Rejected doctors who wait for their money.</summary>
    public int RefundsDue { get; set; }

    public int WaitingPayments { get; set; }

    /// <summary>How many clinics have each plan now.</summary>
    public List<PlanCountDto> Plans { get; set; }
}

public class PlanCountDto
{
    public string NameAr { get; set; }

    public string NameEn { get; set; }

    public int Count { get; set; }
}

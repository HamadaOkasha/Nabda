using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Reports.Dto;

public class GetMonthlyReportDto
{
    [Range(2020, 2100)]
    public int Year { get; set; }

    [Range(1, 12)]
    public int Month { get; set; }
}

public class BranchFiguresDto
{
    /// <summary>Null if the branch was deleted since.</summary>
    public string Name { get; set; }

    public int Total { get; set; }

    public int Completed { get; set; }

    public decimal CompletedValue { get; set; }
}

/// <summary>The appointments whose day is in the month, whenever they were booked.</summary>
public class MonthlyReportDto
{
    public int Total { get; set; }

    public int Online { get; set; }

    public int Reception { get; set; }

    public int WalkIn { get; set; }

    public int Completed { get; set; }

    /// <summary>Of <see cref="Completed"/>: the patients who came through the page.</summary>
    public int CompletedOnline { get; set; }

    /// <summary>Of <see cref="Total"/>: follow-ups of an earlier visit, whatever became of them.</summary>
    public int FollowUps { get; set; }

    /// <summary>Of <see cref="Completed"/>.</summary>
    public int CompletedFollowUps { get; set; }

    /// <summary>The prices of the completed visits, in Egyptian pounds. Not what was paid, which is not recorded yet.</summary>
    public decimal CompletedValue { get; set; }

    public int CancelledByClinic { get; set; }

    public int CancelledByPatient { get; set; }

    public int Missed { get; set; }

    /// <summary>Still to come, or in a session that was not closed.</summary>
    public int Open { get; set; }

    /// <summary>The branches with appointments in the month, the busiest first.</summary>
    public List<BranchFiguresDto> Branches { get; set; }

    public int MessagesSent { get; set; }

    /// <summary>Of the plan the clinic has now.</summary>
    public int MessageAllowance { get; set; }
}

using Nabda.Subscriptions;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Reports.Dto;

public class GetRevenueInput
{
    [Range(2020, 2100)]
    public int Year { get; set; }
}

/// <summary>In Egyptian pounds.</summary>
public class RevenueReportDto
{
    public decimal Paid { get; set; }

    public decimal Refunded { get; set; }

    /// <summary>All twelve months.</summary>
    public List<RevenueMonthDto> Months { get; set; }

    public List<RevenuePlanDto> Plans { get; set; }

    public List<RevenueMethodDto> Methods { get; set; }
}

public class RevenueMonthDto
{
    public int Month { get; set; }

    public int Payments { get; set; }

    public decimal Paid { get; set; }

    public decimal Refunded { get; set; }
}

public class RevenuePlanDto
{
    public string NameAr { get; set; }

    public string NameEn { get; set; }

    public int Payments { get; set; }

    public decimal Paid { get; set; }
}

public class RevenueMethodDto
{
    public PlatformPaymentMethod Method { get; set; }

    public int Payments { get; set; }

    public decimal Paid { get; set; }
}

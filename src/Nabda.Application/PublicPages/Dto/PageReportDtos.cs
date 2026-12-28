using Abp.Application.Services.Dto;
using Nabda.Dto;
using System;
using System.Collections.Generic;

namespace Nabda.PublicPages.Dto;

/// <summary>A doctor whose page has reports that nobody has dealt with.</summary>
public class ReportedDoctorDto
{
    public int DoctorId { get; set; }

    public string DoctorName { get; set; }

    /// <summary>The whole address, in Arabic.</summary>
    public string PageAddress { get; set; }

    public bool IsHidden { get; set; }

    /// <summary>For closing: one that comes later stays open.</summary>
    public long LastReportId { get; set; }

    /// <summary>The oldest first.</summary>
    public List<PageReportDto> Reports { get; set; }
}

public class PageReportDto
{
    public PageReportReason Reason { get; set; }

    public string Details { get; set; }

    public DateTime CreationTime { get; set; }
}

public class GetPageReportsInput : PagedRequestDto
{
}

public class ClosePageReportsInput
{
    public int DoctorId { get; set; }

    public long LastReportId { get; set; }
}

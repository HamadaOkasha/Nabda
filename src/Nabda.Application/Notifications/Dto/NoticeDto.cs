using Abp.Application.Services.Dto;
using System;

namespace Nabda.Notifications.Dto;

public class NoticeDto : EntityDto<Guid>
{
    /// <summary>A name of <see cref="Notices"/>, which tells the screen what it opens.</summary>
    public string Kind { get; set; }

    /// <summary>In the language of the reader.</summary>
    public string Title { get; set; }

    /// <summary>Of the booking.</summary>
    public string Number { get; set; }

    /// <summary>Of the appointment, or the last day of what the notice is about.</summary>
    public DateOnly? Date { get; set; }

    public TimeOnly? Time { get; set; }

    public string Doctor { get; set; }

    /// <summary>The kind of document, in the language of the reader.</summary>
    public string Document { get; set; }

    /// <summary>The appointment, or the application for platform staff.</summary>
    public long? TargetId { get; set; }

    public DateTime CreationTime { get; set; }

    public bool IsRead { get; set; }
}

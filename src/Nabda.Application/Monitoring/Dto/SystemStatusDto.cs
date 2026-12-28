using Nabda.Notifications;
using System;
using System.Collections.Generic;

namespace Nabda.Monitoring.Dto;

public class SystemStatusDto
{
    /// <summary>When the running version was built, in UTC.</summary>
    public DateTime BuiltAt { get; set; }

    /// <summary>On the server, in UTC.</summary>
    public DateTime Time { get; set; }

    /// <summary>Messages and other work that should have been done by now.</summary>
    public int WaitingWork { get; set; }

    /// <summary>Since when the oldest of them waits. Null if there is none.</summary>
    public DateTime? WaitingSince { get; set; }

    /// <summary>Tried as often as allowed in the last 7 days, and given up.</summary>
    public int FailedWork { get; set; }

    /// <summary>Those that failed in the last day, which can be tried again.</summary>
    public int RetryableWork { get; set; }

    /// <summary>Of the last 24 hours.</summary>
    public List<ChannelStatusDto> Channels { get; set; }
}

public class ChannelStatusDto
{
    public NotificationChannel Channel { get; set; }

    public int Sent { get; set; }

    public int Failed { get; set; }
}

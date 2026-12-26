using Abp.Dependency;
using Abp.Timing;
using System;
using System.Collections.Generic;

namespace Nabda.Otp;

/// <summary>Lets each alert through once an hour. Kept in memory, so each instance counts its own.</summary>
public class OtpAlertThrottle : ISingletonDependency
{
    private readonly Dictionary<string, DateTime> _raised = new();

    public bool TryRaise(string alert)
    {
        lock (_raised)
        {
            var now = Clock.Now;
            if (_raised.TryGetValue(alert, out var last) && now - last < TimeSpan.FromHours(1))
            {
                return false;
            }

            _raised[alert] = now;
            return true;
        }
    }
}

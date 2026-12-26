using Abp.Timing;
using System;

namespace Nabda.Authorization.Login;

/// <summary>
/// Login times are stored and compared in UTC. In local time a clock that goes back an hour would
/// keep tickets alive and hide the reuse of a token.
/// </summary>
internal static class LoginClock
{
    public static DateTime UtcNow => Clock.Now.ToUniversalTime();
}

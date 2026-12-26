using Abp.Auditing;
using Nabda.Otp;
using System;
using System.Collections.Concurrent;
using System.Threading.Tasks;

namespace Nabda.SqlTests;

public class TestClientInfoProvider : IClientInfoProvider
{
    public string BrowserInfo => null;

    public string ClientIpAddress { get; set; }

    public string ComputerName => null;
}

public class RecordingOtpAlert : IOtpAlert
{
    public ConcurrentQueue<(int Sent, int Limit)> HalfUsed { get; } = new();

    public ConcurrentQueue<(int Verified, int Total)> FewVerified { get; } = new();

    public Exception Failure { get; set; }

    public Task PlatformLimitHalfUsedAsync(int sentInLastHour, int limit)
    {
        HalfUsed.Enqueue((sentInLastHour, limit));
        return Failure == null ? Task.CompletedTask : Task.FromException(Failure);
    }

    public Task FewCodesVerifiedAsync(int verified, int total)
    {
        FewVerified.Enqueue((verified, total));
        return Task.CompletedTask;
    }
}

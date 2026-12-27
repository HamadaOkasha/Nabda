using Abp.Dependency;
using Castle.Core.Logging;
using System.Threading.Tasks;

namespace Nabda.Otp;

/// <summary>Signs of abuse or of a delivery problem. Each is raised at most once an hour.</summary>
public interface IOtpAlert
{
    Task PlatformLimitHalfUsedAsync(int sentInLastHour, int limit);

    Task FewCodesVerifiedAsync(int verified, int total);
}

public class LogOtpAlert : IOtpAlert, ITransientDependency
{
    public ILogger Logger { get; set; } = NullLogger.Instance;

    public Task PlatformLimitHalfUsedAsync(int sentInLastHour, int limit)
    {
        Logger.Error($"OTP: {sentInLastHour} codes in the last hour, of the {limit} allowed for the platform.");
        return Task.CompletedTask;
    }

    public Task FewCodesVerifiedAsync(int verified, int total)
    {
        Logger.Error($"OTP: only {verified} of the last {total} codes were verified.");
        return Task.CompletedTask;
    }
}

using Abp.Dependency;
using Castle.Core.Logging;
using System.Threading.Tasks;

namespace Nabda.Captcha;

/// <summary>
/// The verifier while no provider is chosen: it accepts nothing, so that nobody can make the platform send
/// messages without a check. A real verifier replaces it.
/// </summary>
public class MissingCaptchaVerifier : ICaptchaVerifier, ITransientDependency
{
    public ILogger Logger { get; set; } = NullLogger.Instance;

    public Task<bool> VerifyAsync(string token)
    {
        Logger.Warn("No CAPTCHA provider is configured, so the request was refused.");
        return Task.FromResult(false);
    }
}

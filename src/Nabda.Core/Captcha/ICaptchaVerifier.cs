using System.Threading.Tasks;

namespace Nabda.Captcha;

/// <summary>The "I am not a robot" check in front of requests that cost money.</summary>
public interface ICaptchaVerifier
{
    /// <param name="token">What the client got from the check. It may be missing.</param>
    Task<bool> VerifyAsync(string token);
}

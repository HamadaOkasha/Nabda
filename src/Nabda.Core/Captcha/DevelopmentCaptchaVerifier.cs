using System.Threading.Tasks;

namespace Nabda.Captcha;

/// <summary>Accepts everything. Registered by the web host in Development only.</summary>
public class DevelopmentCaptchaVerifier : ICaptchaVerifier
{
    public Task<bool> VerifyAsync(string token)
    {
        return Task.FromResult(true);
    }
}

using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Hosting;
using System.Threading.Tasks;

namespace Nabda.Authentication
{
    /// <summary>Says whether a request for a password reset code may send one.</summary>
    public interface IPasswordResetGuard
    {
        Task<bool> AllowsAsync(string captchaToken);
    }

    /// <summary>
    /// CAPTCHA CALL SITE: there is no CAPTCHA provider yet, and without one anyone could have SMS messages sent
    /// at our cost. So codes are sent only in Development. Replace this with ICaptchaVerifier.
    /// </summary>
    public class DevelopmentOnlyPasswordResetGuard : IPasswordResetGuard
    {
        private readonly IWebHostEnvironment _environment;

        public DevelopmentOnlyPasswordResetGuard(IWebHostEnvironment environment)
        {
            _environment = environment;
        }

        public Task<bool> AllowsAsync(string captchaToken)
        {
            return Task.FromResult(_environment.IsDevelopment());
        }
    }
}

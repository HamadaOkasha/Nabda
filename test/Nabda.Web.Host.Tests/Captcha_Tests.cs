using Nabda.Captcha;
using Shouldly;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Web.Host.Tests;

/// <summary>Which verifier the real Web.Core module sets up.</summary>
public class Captcha_Tests
{
    [Theory]
    [InlineData("Development", true)]
    [InlineData("Staging", false)]
    [InlineData("Production", false)]
    public async Task Only_Development_Should_Pass_Without_A_Provider(string environment, bool passes)
    {
        using var host = await FilesTestHost.StartAsync(environment: environment);

        (await host.Resolve<ICaptchaVerifier>().VerifyAsync(null)).ShouldBe(passes);
    }
}

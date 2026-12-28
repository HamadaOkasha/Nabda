using Shouldly;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Web.Host.Tests;

public class RateLimiting_Tests
{
    private const string Login = "/api/TokenAuth/PortalLogin";

    [Theory]
    [InlineData(Login)]
    [InlineData("/api/PasswordReset/RequestCode")]
    [InlineData("/api/services/app/Profile/ChangePassword")]
    [InlineData("/api/services/app/User/ResetPassword")]
    [InlineData("/api/services/app/DoctorRegistration/SendOtp")]
    public async Task Should_Reject_With_Retry_After_Over_The_Limit(string path)
    {
        using var host = await PipelineTestHost.StartAsync();

        (await host.StatusAsync(path)).ShouldBe(200);
        (await host.StatusAsync(path)).ShouldBe(200);
        var rejected = await host.SendAsync(path);

        rejected.Response.StatusCode.ShouldBe(429);
        int.Parse(rejected.Response.Headers["Retry-After"]).ShouldBeInRange(1, 60);
        (await host.StatusAsync(path, "203.0.113.2")).ShouldBe(200);
    }

    [Theory]
    [InlineData("/api/TokenAuth/Refresh")]
    [InlineData("/api/TokenAuth/Logout")]
    public async Task Session_Cookie_Paths_Should_Not_Share_The_Login_Limit(string path)
    {
        using var host = await PipelineTestHost.StartAsync();
        (await host.StatusAsync(Login)).ShouldBe(200);
        (await host.StatusAsync(Login)).ShouldBe(200);
        (await host.StatusAsync(Login)).ShouldBe(429);

        (await host.StatusAsync(path)).ShouldBe(200);
        (await host.StatusAsync(path)).ShouldBe(200);
        (await host.StatusAsync(path)).ShouldBe(429);
    }

    [Fact]
    public async Task Health_Paths_Should_Be_Exempt()
    {
        using var host = await PipelineTestHost.StartAsync();

        for (var i = 0; i < 1100; i++)
        {
            (await host.StatusAsync("/health/live")).ShouldBe(200);
        }
    }

    [Fact]
    public async Task IPv6_Addresses_Should_Share_A_Limit_Per_64_Prefix()
    {
        using var host = await PipelineTestHost.StartAsync();

        (await host.StatusAsync(Login, "2001:db8:1:1::1")).ShouldBe(200);
        (await host.StatusAsync(Login, "2001:db8:1:1:ffff::2")).ShouldBe(200);

        (await host.StatusAsync(Login, "2001:db8:1:1::3")).ShouldBe(429);
        (await host.StatusAsync(Login, "2001:db8:1:2::1")).ShouldBe(200);
    }

    [Fact]
    public async Task IPv4_Mapped_Addresses_Should_Be_Counted_As_IPv4()
    {
        using var host = await PipelineTestHost.StartAsync();

        (await host.StatusAsync(Login, "::ffff:203.0.113.1")).ShouldBe(200);
        (await host.StatusAsync(Login, "203.0.113.1")).ShouldBe(200);

        (await host.StatusAsync(Login, "203.0.113.1")).ShouldBe(429);
        (await host.StatusAsync(Login, "::ffff:203.0.113.2")).ShouldBe(200);
    }
}

using Microsoft.AspNetCore.Http;
using Nabda.Auditing;
using Shouldly;
using System.IO;
using System.Net;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Web.Host.Tests;

public class Https_Tests
{
    private const string Path = "/api/services/app/Session/GetCurrentLoginInformations";

    private static async Task<string> ClientIpAsync(PipelineTestHost host, string remoteIp, string forwardedFor)
    {
        var context = await host.SendAsync(Path, remoteIp, forwardedFor);
        return await new StreamReader(context.Response.Body).ReadToEndAsync();
    }

    [Theory]
    [InlineData("")]
    [InlineData("10.0.0.1")]
    public async Task X_Forwarded_For_From_An_Unknown_Proxy_Should_Be_Ignored(string knownProxies)
    {
        using var host = await PipelineTestHost.StartAsync(knownProxies);

        (await ClientIpAsync(host, "203.0.113.9", "198.51.100.1")).ShouldBe("203.0.113.9");
    }

    [Fact]
    public async Task X_Forwarded_For_From_A_Known_Proxy_Should_Be_Used()
    {
        using var host = await PipelineTestHost.StartAsync("10.0.0.1");

        (await ClientIpAsync(host, "10.0.0.1", "198.51.100.1")).ShouldBe("198.51.100.1");
    }

    [Fact]
    public async Task A_Chain_Of_Known_Proxies_Should_Be_Followed_To_The_Client()
    {
        using var host = await PipelineTestHost.StartAsync("10.0.0.1,10.0.0.2");

        // The first entry was sent by the client itself and must not be believed
        (await ClientIpAsync(host, "10.0.0.1", "192.0.2.66, 198.51.100.1, 10.0.0.2")).ShouldBe("198.51.100.1");
    }

    [Fact]
    public async Task Http_Should_Be_Redirected_Except_Health()
    {
        using var host = await PipelineTestHost.StartAsync(httpsRedirection: true);

        var redirected = await host.SendAsync(Path, scheme: "http");

        redirected.Response.StatusCode.ShouldBe(307);
        redirected.Response.Headers["Location"].ToString().ShouldBe("https://api.example.test" + Path);
        (await host.StatusAsync("/health/live", scheme: "http")).ShouldBe(200);
        (await host.StatusAsync("/health/ready", scheme: "http")).ShouldBe(200);
    }

    [Fact]
    public void Audit_Client_IP_Should_Not_Come_From_Request_Headers()
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("::ffff:203.0.113.9");
        context.Request.Headers["X-Forwarded-For"] = "198.51.100.1";
        context.Request.Headers["X-Real-IP"] = "198.51.100.2";

        var provider = new ConnectionClientInfoProvider(new HttpContextAccessor { HttpContext = context });

        provider.ClientIpAddress.ShouldBe("203.0.113.9");
    }
}

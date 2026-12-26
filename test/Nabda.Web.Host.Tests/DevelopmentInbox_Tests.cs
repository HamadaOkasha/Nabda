using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Nabda.Notifications;
using Nabda.Web.Host.Startup;
using Shouldly;
using System.Net;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Web.Host.Tests;

public class DevelopmentInbox_Tests
{
    [Fact]
    public async Task Development_Should_Show_The_Fake_Messages()
    {
        using var host = await StartAsync(Environments.Development);

        var response = await host.GetTestClient().GetAsync("/dev/inbox");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).ShouldContain("code 123456");
    }

    [Theory]
    [InlineData("Staging")]
    [InlineData("Production")]
    public async Task The_Inbox_Should_Not_Exist_Outside_Development(string environment)
    {
        using var host = await StartAsync(environment);

        var response = await host.GetTestClient().GetAsync("/dev/inbox");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private static Task<IHost> StartAsync(string environment)
    {
        var inbox = new DevelopmentInbox();
        inbox.Add(new NotificationMessage("+201012345678", null, "code 123456"));

        return new HostBuilder()
            .ConfigureWebHost(web => web
                .UseTestServer()
                .UseEnvironment(environment)
                .ConfigureServices(services =>
                {
                    services.AddRouting();
                    services.AddSingleton(inbox);
                })
                .Configure((context, app) =>
                {
                    app.UseRouting();
                    app.UseEndpoints(endpoints => DevelopmentInboxEndpoint.Map(endpoints, context.HostingEnvironment));
                }))
            .StartAsync();
    }
}

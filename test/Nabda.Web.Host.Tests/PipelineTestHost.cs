using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Nabda.Web.Host.Startup;
using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Tests;

/// <summary>
/// The real HTTPS and rate limiting setup in front of an endpoint that answers 200 to everything.
/// </summary>
public sealed class PipelineTestHost : System.IDisposable
{
    private readonly IHost _host;

    private PipelineTestHost(IHost host)
    {
        _host = host;
    }

    public static async Task<PipelineTestHost> StartAsync(string knownProxies = "", bool httpsRedirection = false, int permitLimit = 2)
    {
        var settings = new Dictionary<string, string>
        {
            ["App:KnownProxies"] = knownProxies,
            ["App:HttpsRedirection"] = httpsRedirection.ToString()
        };

        foreach (var group in new[] { "Global", "TokenAuth", "Refresh", "PasswordReset", "ChangePassword", "DoctorRegistration" })
        {
            // The global limit is out of the way, so that the path limits are what is tested
            settings[$"RateLimiting:{group}:PermitLimit"] = (group == "Global" ? 1000 : permitLimit).ToString();
            settings[$"RateLimiting:{group}:WindowSeconds"] = "60";
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

        var host = await new HostBuilder()
            .ConfigureWebHost(web => web
                .UseTestServer()
                .UseEnvironment(Environments.Production)
                .ConfigureServices(services =>
                {
                    services.AddRouting();
                    HttpsConfigurer.Configure(services, configuration);
                    RateLimitingConfigurer.Configure(services, configuration);
                })
                .Configure((context, app) =>
                {
                    HttpsConfigurer.Use(app, context.HostingEnvironment, configuration);
                    app.UseRouting();
                    app.UseRateLimiter();
                    app.Run(httpContext => httpContext.Response.WriteAsync(httpContext.Connection.RemoteIpAddress.ToString()));
                }))
            .StartAsync();

        return new PipelineTestHost(host);
    }

    public Task<HttpContext> SendAsync(string path, string remoteIp = "203.0.113.1", string forwardedFor = null, string scheme = "https")
    {
        return _host.GetTestServer().SendAsync(context =>
        {
            context.Request.Method = "POST";
            context.Request.Scheme = scheme;
            context.Request.Host = new HostString("api.example.test");
            context.Request.Path = path;
            context.Connection.RemoteIpAddress = IPAddress.Parse(remoteIp);
            if (forwardedFor != null)
            {
                context.Request.Headers["X-Forwarded-For"] = forwardedFor;
            }
        });
    }

    public async Task<int> StatusAsync(string path, string remoteIp = "203.0.113.1", string forwardedFor = null, string scheme = "https")
    {
        return (await SendAsync(path, remoteIp, forwardedFor, scheme)).Response.StatusCode;
    }

    public void Dispose()
    {
        _host.Dispose();
    }
}

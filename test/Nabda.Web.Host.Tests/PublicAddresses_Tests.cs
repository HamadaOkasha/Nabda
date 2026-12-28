using Abp;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Nabda.Web.Host.Startup;
using Shouldly;
using System.Collections.Generic;
using Xunit;

namespace Nabda.Web.Host.Tests;

public class PublicAddresses_Tests
{
    private const string Good = "https://nabda.example.test";

    [Theory]
    [InlineData("App:CorsOrigins", "http://localhost:4144")]
    [InlineData("App:CorsOrigins", Good + ", http://127.0.0.1:3000")]
    [InlineData("App:ServerRootAddress", "https://[::1]:44144/")]
    [InlineData("App:ClientRootAddress", "")]
    [InlineData("App:ClientRootAddress", "nabda")]
    [InlineData("App:PortalOrigins", "http://localhost:4144")]
    [InlineData("App:PatientOrigins", "http://localhost:4144")]
    public void This_Machine_Should_Be_Refused_Only_In_Production(string key, string value)
    {
        Should.Throw<AbpInitializationException>(() => Check("Production", key, value)).Message.ShouldContain(key);

        Check("Staging", key, value);
        Check("Development", key, value);
        Check("Production", key, Good + "," + Good);
    }

    private static void Check(string environment, string key, string value)
    {
        var values = new Dictionary<string, string>
        {
            ["App:ServerRootAddress"] = Good, ["App:ClientRootAddress"] = Good, ["App:CorsOrigins"] = Good, [key] = value
        };

        PublicAddresses.Check(
            new ConfigurationBuilder().AddInMemoryCollection(values).Build(), new Environment { EnvironmentName = environment });
    }

    private class Environment : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; }
        public string ApplicationName { get; set; }
        public string WebRootPath { get; set; }
        public string ContentRootPath { get; set; }
        public IFileProvider WebRootFileProvider { get; set; }
        public IFileProvider ContentRootFileProvider { get; set; }
    }
}

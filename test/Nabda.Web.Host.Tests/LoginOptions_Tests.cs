using Microsoft.Extensions.Configuration;
using Nabda.Authentication;
using Nabda.Authorization.Login;
using Shouldly;
using System;
using System.Collections.Generic;
using Xunit;

namespace Nabda.Web.Host.Tests;

public class LoginOptions_Tests
{
    [Fact]
    public void Failures_Should_Be_Rounded_To_Two_Seconds_By_Default()
    {
        Create(isDevelopment: false).FailureDelay.ShouldBe(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void Cors_Origins_Should_Allow_Sessions_Only_In_Development()
    {
        var cors = ("App:CorsOrigins", "http://localhost:4144/,http://localhost:8080");

        Create(true, cors).Allows(LoginClient.Portal, "http://localhost:4144").ShouldBeTrue();
        Create(true, cors).Allows(LoginClient.Patient, "http://localhost:8080").ShouldBeTrue();
        Create(false, cors).Allows(LoginClient.Portal, "http://localhost:4144").ShouldBeFalse();
        Create(false, cors).Allows(LoginClient.Patient, "http://localhost:4144").ShouldBeFalse();

        // A list of its own replaces the fallback
        var own = Create(true, cors, ("App:PortalOrigins", "https://portal.example.test"));
        own.Allows(LoginClient.Portal, "http://localhost:4144").ShouldBeFalse();
        own.Allows(LoginClient.Patient, "http://localhost:4144").ShouldBeTrue();
    }

    private static LoginOptions Create(bool isDevelopment, params (string Key, string Value)[] settings)
    {
        var values = new Dictionary<string, string>();
        foreach (var (key, value) in settings)
        {
            values[key] = value;
        }

        return LoginOptions.Create(new ConfigurationBuilder().AddInMemoryCollection(values).Build(), isDevelopment);
    }
}

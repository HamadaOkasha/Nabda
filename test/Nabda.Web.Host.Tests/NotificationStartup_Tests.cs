using Shouldly;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Web.Host.Tests;

/// <summary>
/// Starts the API in its own process, because ABP keeps static state.
/// </summary>
public class NotificationStartup_Tests
{
    [Fact]
    public async Task The_Api_Should_Not_Start_In_Production_Without_A_Sms_Provider()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "Nabda.sln")))
        {
            root = root.Parent;
        }

        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = Path.Combine(root.FullName, "src", "Nabda.Web.Host"),
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        start.ArgumentList.Add(typeof(Startup.Startup).Assembly.Location);
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        start.Environment["Kestrel__Endpoints__Http__Url"] = "http://127.0.0.1:0";
        foreach (var address in new[] { "ServerRootAddress", "ClientRootAddress", "CorsOrigins" })
        {
            start.Environment["App__" + address] = "https://nabda.example.test";
        }

        // Never reached: the settings are checked before the database is used.
        start.Environment["ConnectionStrings__Default"] = "Server=127.0.0.1,1; Database=None; User Id=none; Password=none; Connect Timeout=1";
        start.Environment["Encryption__PassPhrase"] = Guid.NewGuid().ToString();
        start.Environment["Authentication__JwtBearer__SecurityKey"] = Guid.NewGuid().ToString();
        start.Environment["Notifications__Sms__Provider"] = "";
        start.Environment["Notifications__WhatsApp__Provider"] = "Disabled";
        // Checked earlier than the providers. Never created: the start fails first
        start.Environment["FileStorage__RootPath"] = Path.Combine(Path.GetTempPath(), "nabda-startup-" + Guid.NewGuid().ToString("N"));

        using var process = Process.Start(start);
        try
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            var output = process.StandardOutput.ReadToEndAsync(deadline.Token);
            var error = process.StandardError.ReadToEndAsync(deadline.Token);
            await process.WaitForExitAsync(deadline.Token);

            process.ExitCode.ShouldNotBe(0);
            (await output + await error).ShouldContain("Configuration value 'Notifications:Sms:Provider' is missing");
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(true);
            }
        }
    }
}

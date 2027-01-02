using Abp.Domain.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nabda.Bookings;
using Nabda.Notifications;
using Nabda.Outbox;
using Nabda.Privacy;
using Nabda.Timing;
using Shouldly;
using System;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Api.Tests;

/// <summary>The pages for the employees of Nabda: texts, settings, logs, income, the state of the system and privacy.</summary>
[Collection(ApiCollection.Name)]
public class PlatformAdmin_Tests : PublishedDoctorTestBase
{
    private const string Root = "/api/services/app/";

    /// <summary>What a message for the user is answered with.</summary>
    private const HttpStatusCode Refused = HttpStatusCode.InternalServerError;

    public PlatformAdmin_Tests(ApiFixture api)
        : base(api)
    {
    }

    [Theory]
    [InlineData("GET", "MessageText/GetAll")]
    [InlineData("GET", "PlatformSettings/Get")]
    [InlineData("GET", "PlatformSettings/GetContactLinks")]
    [InlineData("GET", "AuditLog/GetStaffActions?From=2026-01-01&To=2026-01-02")]
    [InlineData("GET", "AuditLog/GetFileAccess?From=2026-01-01&To=2026-01-02")]
    [InlineData("GET", "RevenueReport/Get?Year=2026")]
    [InlineData("GET", "SystemStatus/Get")]
    [InlineData("POST", "SystemStatus/RetryFailed")]
    [InlineData("GET", "Privacy/GetRequests")]
    [InlineData("GET", "Privacy/GetBreaches")]
    public async Task Only_Employees_With_The_Permission_May_Use_Them(string method, string path)
    {
        var (_, doctor) = await CreateDoctorAsync();
        var admin = await AdminAsync();

        (await SendAsync(new HttpMethod(method), Root + path, null)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await SendAsync(new HttpMethod(method), Root + path, doctor)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await SendAsync(new HttpMethod(method), Root + path, admin)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_Changed_Text_Is_Sent_Until_It_Is_Restored()
    {
        const string name = "PatientMessage_Reminder";
        var admin = await AdminAsync();
        var english = CultureInfo.GetCultureInfo("en");
        var before = await TextAsync(name, english);

        // It lost the link, has another placeholder, or a brace that is none
        foreach (var wrong in new[] { "{0} {1} {2} {3}", before + " {5}", before + " }" })
        {
            (await UpdateTextAsync(admin, name, wrong)).StatusCode.ShouldBe(Refused);
        }

        (await UpdateTextAsync(admin, "PatientMessage_Nothing", before)).StatusCode.ShouldBe(Refused);
        const string text = "Do not forget {1}: {2} {3}, number {0}. {4}";
        (await UpdateTextAsync(admin, name, text)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await TextAsync(name, english)).ShouldBe(text);
        (await TextAsync(name, CultureInfo.GetCultureInfo("ar"))).ShouldNotBe(text);

        (await SendAsync(HttpMethod.Post, Root + "MessageText/Reset", admin,
            JsonContent.Create(new { name, language = "en" }))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await TextAsync(name, english)).ShouldBe(before);
    }

    [Fact]
    public async Task Settings_Stay_Within_Their_Bounds()
    {
        var admin = await AdminAsync();
        var settings = (await ResultAsync(admin, "PlatformSettings/Get")).GetProperty("items").EnumerateArray().ToList();
        settings.ShouldAllBe(s => s.GetProperty("min").GetInt32() < s.GetProperty("max").GetInt32());

        const string hours = "App.Booking.ReminderHours";
        (await SetAsync(admin, hours, 14)).StatusCode.ShouldBe(Refused);
        (await SetAsync(admin, "App.Otp.MaxAttempts", 100)).StatusCode.ShouldBe(Refused); // Not theirs
        (await SetAsync(admin, hours, 15)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ResultAsync(admin, "PlatformSettings/Get")).GetProperty("items").EnumerateArray()
            .Single(s => s.GetProperty("name").GetString() == hours).GetProperty("value").GetInt32().ShouldBe(15);
        (await SetAsync(admin, hours, 24)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_Footer_Shows_The_Contact_Links_That_Are_Set()
    {
        var admin = await AdminAsync();
        try
        {
            (await SetLinksAsync((await CreateDoctorAsync()).Token, new { phone = "19123" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await PageAsync("/en")).ShouldNotContain("footer-links");

            // One of them is wrong: it is named, and nothing is saved
            var refused = await SetLinksAsync(admin, new { phone = "19123", tikTok = "https://evil.com/@nabda" });
            refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await refused.Content.ReadAsStringAsync()).ShouldContain("tikTok", Case.Insensitive);
            (await PageAsync("/en")).ShouldNotContain("19123");

            (await SetLinksAsync(admin, new
            {
                phone = "01098765432", whatsApp = "01198765432", facebook = "facebook.com/nabda", youTube = "https://www.youtube.com/@nabda"
            })).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await ResultAsync(admin, "PlatformSettings/GetContactLinks")).GetProperty("facebook").GetString()
                .ShouldBe("https://facebook.com/nabda");

            var english = await PageAsync("/en/about");
            english.ShouldContain("href=\"tel:+201098765432\" aria-label=\"Phone 01098765432\"");
            english.ShouldContain("href=\"https://wa.me/201198765432\" rel=\"noopener\" aria-label=\"WhatsApp\"");
            english.ShouldContain("href=\"https://facebook.com/nabda\" rel=\"noopener\" aria-label=\"Facebook\"");
            english.ShouldContain("href=\"https://www.youtube.com/@nabda\"");
            english.ShouldNotContain("aria-label=\"TikTok\"");
            english.ShouldNotContain("style=\"");
            (await PageAsync("/ar")).ShouldContain("aria-label=\"فيسبوك\"");
            (await PageAsync("/en/contact")).ShouldContain("<bdi dir=\"ltr\">01198765432</bdi>");

            // A page about a failure reads nothing
            (await PageAsync("/en/nothing", HttpStatusCode.NotFound)).ShouldNotContain("footer-links");
        }
        finally
        {
            // The other tests use the same database
            (await SetLinksAsync(admin, new { })).StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        (await PageAsync("/en")).ShouldNotContain("footer-links");
    }

    [Fact]
    public async Task The_Audit_Log_Shows_Employees_And_Not_Clinics()
    {
        var admin = await AdminAsync();
        var (_, doctor) = await CreateDoctorAsync();
        await SendAsync(HttpMethod.Get, Root + "DoctorApplication/Get", doctor);
        await ResultAsync(admin, "SystemStatus/Get");
        var today = EgyptTime.Today(DateTime.UtcNow);

        var log = await ResultAsync(admin, $"AuditLog/GetStaffActions?From={today:yyyy-MM-dd}&To={today:yyyy-MM-dd}&MaxResultCount=100");
        var rows = log.GetProperty("items").EnumerateArray().ToList();
        rows.ShouldNotBeEmpty();
        rows.ShouldAllBe(r => r.GetProperty("userName").GetString() == "admin");

        (await SendAsync(HttpMethod.Get, Root + "AuditLog/GetStaffActions?From=2026-01-01&To=2026-12-31", admin))
            .StatusCode.ShouldBe(Refused);
    }

    [Fact]
    public async Task Work_That_Failed_Can_Be_Tried_Again()
    {
        var admin = await AdminAsync();
        long recent = 0, old = 0;
        await InUnitOfWorkAsync(async services =>
        {
            var work = services.GetRequiredService<IOutboxMessageRepository>();
            recent = await work.InsertAndGetIdAsync(Failed(DateTime.UtcNow.AddHours(-1)));
            old = await work.InsertAndGetIdAsync(Failed(DateTime.UtcNow.AddDays(-2)));
            return true;
        });
        (await ResultAsync(admin, "SystemStatus/Get")).GetProperty("failedWork").GetInt32().ShouldBeGreaterThanOrEqualTo(2);
        (await ResultAsync(admin, "SystemStatus/Get")).GetProperty("retryableWork").GetInt32().ShouldBeGreaterThanOrEqualTo(1);

        (await SendAsync(HttpMethod.Post, Root + "SystemStatus/RetryFailed", admin)).StatusCode.ShouldBe(HttpStatusCode.OK);

        await InUnitOfWorkAsync(async services =>
        {
            var work = services.GetRequiredService<IOutboxMessageRepository>();
            var messages = await work.GetAll().AsNoTracking().Where(m => m.Id == recent || m.Id == old).ToListAsync();
            messages.Single(m => m.Id == recent).FailedAt.ShouldBeNull();
            messages.Single(m => m.Id == old).FailedAt.ShouldNotBeNull();
            await work.DeleteAsync(recent);
            await work.DeleteAsync(old);
            return true;
        });
    }

    [Fact]
    public async Task A_Request_Is_Answered_Once_And_A_Leak_Has_Its_Deadlines()
    {
        var admin = await AdminAsync();
        var phone = "010" + Random.Shared.Next(10000000, 99999999);
        var input = new { fullName = "Mona Ahmed", phoneNumber = phone, kind = 1, details = "By phone" };
        for (var i = 0; i < 2; i++) // Pressed twice
        {
            (await SendAsync(HttpMethod.Post, Root + "Privacy/CreateRequest", admin, JsonContent.Create(input)))
                .StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        var request = (await ResultAsync(admin, "Privacy/GetRequests?MaxResultCount=100")).GetProperty("items").EnumerateArray()
            .Where(r => r.GetProperty("phoneNumber").GetString().EndsWith(phone[1..])).ShouldHaveSingleItem();
        request.GetProperty("dueOn").GetString().ShouldBe(
            WorkingDays.Add(EgyptTime.Today(DateTime.UtcNow), 6).ToString("yyyy-MM-dd"));
        var close = new { id = request.GetProperty("id").GetInt64(), answer = "Sent" };
        (await SendAsync(HttpMethod.Post, Root + "Privacy/CloseRequest", admin, JsonContent.Create(close)))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SendAsync(HttpMethod.Post, Root + "Privacy/CloseRequest", admin, JsonContent.Create(close)))
            .StatusCode.ShouldBe(Refused);

        var found = new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc);
        var description = "Lost laptop " + Guid.NewGuid();
        (await SaveBreachAsync(admin, new { discoveredAt = found, description, authorityToldAt = found.AddHours(-1) }))
            .StatusCode.ShouldBe(Refused);
        (await SaveBreachAsync(admin, new { discoveredAt = found, description, authorityToldAt = found.AddDays(1) }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        var breach = (await ResultAsync(admin, "Privacy/GetBreaches?MaxResultCount=100")).GetProperty("items").EnumerateArray()
            .Single(b => b.GetProperty("description").GetString() == description);
        breach.GetProperty("authorityDueAt").GetDateTime().ShouldBe(found.AddDays(3));
        breach.GetProperty("peopleDueOn").GetString().ShouldBe("2026-12-24"); // Told on Monday the 21st
    }

    [Theory]
    [InlineData("2026-12-23", 1, "2026-12-24")]
    [InlineData("2026-12-24", 1, "2026-12-27")] // Over Friday and Saturday
    [InlineData("2026-12-25", 6, "2027-01-03")]
    public void Working_Days_Skip_The_Weekend(string from, int days, string expected)
    {
        WorkingDays.Add(DateOnly.Parse(from), days).ShouldBe(DateOnly.Parse(expected));
    }

    private static OutboxMessage Failed(DateTime at)
    {
        return new OutboxMessage
        {
            EventType = PatientNotification.Type, PayloadJson = "{\"AppointmentId\":0,\"Message\":1}",
            NextAttemptAt = at, FailedAt = at, Attempts = 8
        };
    }

    private async Task<string> AdminAsync()
    {
        return await TokenAsync(await PortalLoginAsync("admin"));
    }

    private Task<string> TextAsync(string name, CultureInfo culture)
    {
        return InUnitOfWorkAsync(services => services.GetRequiredService<MessageTexts>().GetAsync(name, culture));
    }

    private Task<HttpResponseMessage> UpdateTextAsync(string token, string name, string text)
    {
        return SendAsync(HttpMethod.Put, Root + "MessageText/Update", token, JsonContent.Create(new { name, language = "en", text }));
    }

    private Task<HttpResponseMessage> SetAsync(string token, string name, int value)
    {
        return SendAsync(HttpMethod.Put, Root + "PlatformSettings/Update", token,
            JsonContent.Create(new { settings = new[] { new { name, value } } }));
    }

    private Task<HttpResponseMessage> SetLinksAsync(string token, object links)
    {
        return SendAsync(HttpMethod.Put, Root + "PlatformSettings/UpdateContactLinks", token, JsonContent.Create(links));
    }

    private async Task<string> PageAsync(string path, HttpStatusCode status = HttpStatusCode.OK)
    {
        var response = await Api.Client.GetAsync(path);
        response.StatusCode.ShouldBe(status, path);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }

    private Task<HttpResponseMessage> SaveBreachAsync(string token, object input)
    {
        return SendAsync(HttpMethod.Post, Root + "Privacy/SaveBreach", token, JsonContent.Create(input));
    }

    private async Task<JsonElement> ResultAsync(string token, string path)
    {
        var response = await SendAsync(HttpMethod.Get, Root + path, token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("result");
    }
}

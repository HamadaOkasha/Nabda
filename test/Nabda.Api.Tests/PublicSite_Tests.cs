using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Nabda.Authorization.Users;
using Shouldly;
using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Api.Tests;

/// <summary>
/// The public site inside the real API: its own addresses, and that the portal and the API are left as they were.
/// </summary>
[Collection(ApiCollection.Name)]
public class PublicSite_Tests : ApiTestBase
{
    private const string Root = SiteAddress;

    private const string Csp =
        "default-src 'none'; style-src 'self'; img-src 'self'; font-src 'self'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'";

    public PublicSite_Tests(ApiFixture api)
        : base(api)
    {
    }

    [Theory]
    [InlineData("ar", "rtl", "مواعيد الأطباء | نبضة", "ابحث عن طبيب بالاسم", "en", "English")]
    [InlineData("en", "ltr", "Doctor appointments | Nabda", "Find a doctor by name", "ar", "العربية")]
    public async Task A_Page_Has_Its_Language_And_Links(string language, string direction, string title, string sentence, string other, string otherName)
    {
        var html = await GetPageAsync("/" + language, HttpStatusCode.OK);

        html.ShouldContain($"<html lang=\"{language}\" dir=\"{direction}\">");
        html.ShouldContain($"<title>{title}</title>");
        html.ShouldContain($"<meta name=\"description\" content=\"{sentence}");
        html.ShouldContain($"<link rel=\"canonical\" href=\"{Root}/{language}\" />");
        html.ShouldContain($"<link rel=\"alternate\" hreflang=\"ar\" href=\"{Root}/ar\" />");
        html.ShouldContain($"<link rel=\"alternate\" hreflang=\"en\" href=\"{Root}/en\" />");
        html.ShouldContain($"<link rel=\"alternate\" hreflang=\"x-default\" href=\"{Root}/ar\" />");
        html.ShouldContain($"href=\"/{other}\" hreflang=\"{other}\" lang=\"{other}\">{otherName}</a>");
        html.ShouldNotContain("[Public"); // ABP shows a missing text as [Name]
        html.ShouldNotContain("<script");
        html.ShouldNotContain("style=\"");
    }

    [Theory]
    [InlineData("/ar/about", "عن نبضة", true)]
    [InlineData("/en/about", "About Nabda", true)]
    [InlineData("/ar/contact", "تواصل معنا", true)]
    [InlineData("/en/contact", "Contact us", true)]
    [InlineData("/ar/privacy", "سياسة الخصوصية", false)] // The text is temporary
    [InlineData("/en/privacy", "Privacy policy", false)]
    public async Task The_Pages_About_Nabda_Can_Be_Read(string path, string title, bool isIndexed)
    {
        var html = await GetPageAsync(path, HttpStatusCode.OK);

        html.ShouldContain($"<h1>{title}</h1>");
        html.ShouldContain($"href=\"{PortalOrigin}/account/register?lang={path[1..3]}\"");
        html.ShouldContain($"href=\"{PortalOrigin}/account/login?lang={path[1..3]}\"");
        html.ShouldNotContain("[Public");
        html.Contains("noindex").ShouldBe(!isIndexed);
        (await Api.Client.GetStringAsync("/sitemap.xml")).Contains($"<loc>{Root}{path}</loc>").ShouldBe(isIndexed);
    }

    [Fact]
    public async Task The_Root_Redirects_To_Arabic()
    {
        var response = await Api.Client.GetAsync("/");

        response.StatusCode.ShouldBe(HttpStatusCode.MovedPermanently);
        response.Headers.Location.ToString().ShouldBe("/ar");
    }

    [Fact]
    public async Task Cookies_Headers_And_The_Host_Name_Do_Not_Change_A_Page()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/ar?culture=en&ui-culture=en");
        request.Headers.Add("Accept-Language", "en-US");
        request.Headers.Add("Cookie", ".AspNetCore.Culture=c%3Den%7Cuic%3Den; Abp.Localization.CultureName=en");
        request.Headers.Host = "attacker.example";

        var html = await (await Api.Client.SendAsync(request)).Content.ReadAsStringAsync();

        html.ShouldContain("<html lang=\"ar\" dir=\"rtl\">");
        html.ShouldContain("ابحث عن طبيب بالاسم");
        html.ShouldContain($"<link rel=\"canonical\" href=\"{Root}/ar\" />");
        html.ShouldNotContain("attacker.example");
    }

    [Theory]
    [InlineData("/fr", "ar", "الصفحة غير موجودة")]
    [InlineData("/ar-EG", "ar", "الصفحة غير موجودة")]
    [InlineData("/nothing", "ar", "الصفحة غير موجودة")]
    [InlineData("/application/users", "ar", "الصفحة غير موجودة")] // Not the portal's /app
    [InlineData("/ar/nothing", "ar", "الصفحة غير موجودة")]
    [InlineData("/en/nothing", "en", "Page not found")]
    [InlineData("/en/nothing.php", "en", "Page not found")]
    [InlineData("/ar/Index", "ar", "الصفحة غير موجودة")]
    [InlineData("/en/error/404", "en", "Page not found")]
    [InlineData("/site-error/500", "ar", "الصفحة غير موجودة")]
    public async Task An_Unknown_Public_Address_Is_A_404_Page(string path, string language, string title)
    {
        var html = await GetPageAsync(path, HttpStatusCode.NotFound);

        html.ShouldContain($"<html lang=\"{language}\"");
        html.ShouldContain($"<h1>{title}</h1>");
        html.ShouldContain("<meta name=\"robots\" content=\"noindex\" />");
        html.ShouldNotContain("rel=\"canonical\"");
        html.ShouldNotContain("portal client");
    }

    [Theory]
    [InlineData("/app")]
    [InlineData("/app/users")]
    [InlineData("/account/login")]
    [InlineData("/api/nothing")]
    [InlineData("/swagger")]
    [InlineData("/index.html")]
    public async Task The_Portal_Client_Is_Served_As_Before(string path)
    {
        var response = await Api.Client.GetAsync(path);

        // The fallback keeps the status 404 while it sends the index page: unchanged by the public site
        response.StatusCode.ShouldBe(path == "/index.html" ? HttpStatusCode.OK : HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync()).ShouldBe(ApiFixture.PortalPage);
        ShouldNotBePublic(response);
    }

    [Theory]
    [InlineData("/health/live", "Healthy")]
    [InlineData("/health/ready", "Healthy")]
    [InlineData("/AbpUserConfiguration/GetAll", "\"localization\"")]
    [InlineData("/AbpScripts/GetScripts", "abp.localization")]
    [InlineData("/AbpServiceProxies/GetAll", "abp.services")]
    [InlineData("/api/services/app/Session/GetCurrentLoginInformations", "\"success\":true")]
    public async Task The_Api_Answers_As_Before(string path, string expected)
    {
        var response = await Api.Client.GetAsync(path);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).ShouldContain(expected);
        ShouldNotBePublic(response);
    }

    [Theory]
    [InlineData("/api/services/app/User/GetAll", HttpStatusCode.Unauthorized)]
    [InlineData("/api/services/app/Nothing/Get", HttpStatusCode.NotFound)]
    [InlineData("/api/files/00000000-0000-0000-0000-000000000001", HttpStatusCode.Unauthorized)]
    [InlineData("/signalr", HttpStatusCode.Unauthorized)]
    public async Task The_Apis_Failures_Are_As_Before(string path, HttpStatusCode status)
    {
        var response = await Api.Client.GetAsync(path);

        (await response.Content.ReadAsStringAsync()).ShouldNotContain("<html");
        ShouldNotBePublic(response);
        if (path != "/signalr")
        {
            response.StatusCode.ShouldBe(status);
        }
    }

    [Fact]
    public async Task A_Public_Page_Does_Not_See_The_Portals_Login()
    {
        var tenant = await CreateTenantAsync();
        var phone = NewPhone();
        await CreateUserAsync(tenant.Id, UserType.Receptionist, phone);
        var login = await PortalLoginAsync(phone);
        var token = (await ResultAsync(login)).GetProperty("accessToken").GetString();

        using var request = new HttpRequestMessage(HttpMethod.Get, "/ar");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("Cookie", Cookie(login));
        var response = await Api.Client.SendAsync(request);

        response.Headers.GetValues(PublicPageProbe.UserHeader).ShouldBe(new[] { "anonymous" });
        response.Headers.Contains("Set-Cookie").ShouldBeFalse();
    }

    [Theory]
    [InlineData("/ar?fail=1", "حدث خطأ")]
    [InlineData("/en?fail=1", "Something went wrong")]
    public async Task A_Failure_Is_A_500_Page_Without_Details(string path, string title)
    {
        var html = await GetPageAsync(path, HttpStatusCode.InternalServerError);

        html.ShouldContain($"<h1>{title}</h1>");
        html.ShouldNotContain(PublicPageProbe.FailureSecret);
        html.ShouldNotContain("InvalidOperationException");
    }

    [Fact]
    public async Task A_Rejected_Post_Keeps_Its_Status()
    {
        var response = await Api.Client.PostAsync("/en", new StringContent(""));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain("<h1>Something went wrong</h1>");
    }

    [Theory]
    [InlineData("/ar", HttpStatusCode.OK, "no-cache")]
    [InlineData("/en/nothing", HttpStatusCode.NotFound, "no-store")]
    [InlineData("/ar?fail=1", HttpStatusCode.InternalServerError, "no-store")]
    [InlineData("/robots.txt", HttpStatusCode.OK, "no-cache")]
    [InlineData("/public/site.css", HttpStatusCode.OK, "public, max-age=86400")]
    [InlineData("/public/site.css?v=1", HttpStatusCode.OK, "public, max-age=31536000, immutable")]
    [InlineData("/public/fonts/plex-arabic-400.woff2?v=1", HttpStatusCode.OK, "public, max-age=31536000, immutable")]
    [InlineData("/public/img/logo.svg", HttpStatusCode.OK, "public, max-age=86400")]
    public async Task Public_Responses_Carry_Their_Headers(string path, HttpStatusCode status, string cacheControl)
    {
        var response = await Api.Client.GetAsync(path);

        response.StatusCode.ShouldBe(status);
        Header(response, "Cache-Control").ShouldBe(cacheControl);
        Header(response, "Content-Security-Policy").ShouldBe(Csp);
        Header(response, "X-Content-Type-Options").ShouldBe("nosniff");
        Header(response, "X-Frame-Options").ShouldBe("DENY");
        Header(response, "Referrer-Policy").ShouldBe("strict-origin-when-cross-origin");
        Header(response, "Permissions-Policy").ShouldContain("camera=()");
        Header(response, "Cross-Origin-Opener-Policy").ShouldBe("same-origin");
    }

    [Theory]
    [InlineData("/ar")]
    [InlineData("/en/nothing")]
    [InlineData("/public/site.css")]
    [InlineData("/")]
    public async Task Only_Production_May_Be_Indexed(string path)
    {
        Header(await Api.Client.GetAsync(path), "X-Robots-Tag").ShouldBeNull();
        (await Api.Client.GetStringAsync("/robots.txt")).ShouldBe($"User-agent: *\nAllow: /\n\nSitemap: {Root}/sitemap.xml\n");

        var environment = Api.Services.GetRequiredService<IWebHostEnvironment>();
        environment.EnvironmentName = Environments.Staging;
        try
        {
            Header(await Api.Client.GetAsync(path), "X-Robots-Tag").ShouldBe("noindex, nofollow");
            (await Api.Client.GetStringAsync("/robots.txt")).ShouldBe("User-agent: *\nDisallow: /\n");
        }
        finally
        {
            environment.EnvironmentName = Environments.Production;
        }
    }

    [Fact]
    public async Task Public_Pages_Have_Their_Own_Limit_Per_Address()
    {
        const string visitor = "203.0.113.50";

        for (var i = 0; i < ApiFixture.PublicPageLimit; i++)
        {
            (await SendAsync("/robots.txt", visitor)).Response.StatusCode.ShouldBe(200);
        }

        var rejected = await SendAsync("/en", visitor);
        rejected.Response.StatusCode.ShouldBe(429);
        rejected.Response.Headers["Retry-After"].ToString().ShouldNotBeEmpty();
        (await new StreamReader(rejected.Response.Body).ReadToEndAsync()).ShouldContain("<h1>Too many requests</h1>");

        (await SendAsync("/ar", "203.0.113.51")).Response.StatusCode.ShouldBe(200);
        // Files, health probes and the API are not counted
        (await SendAsync("/public/site.css", visitor)).Response.StatusCode.ShouldBe(200);
        (await SendAsync("/health/live", visitor)).Response.StatusCode.ShouldBe(200);
        (await SendAsync("/api/services/app/Session/GetCurrentLoginInformations", visitor)).Response.StatusCode.ShouldBe(200);
    }

    private Task<HttpContext> SendAsync(string path, string remoteIp)
    {
        return Api.Server.SendAsync(context =>
        {
            context.Request.Method = "GET";
            context.Request.Scheme = "https";
            context.Request.Host = new HostString("localhost");
            context.Request.Path = path;
            context.Connection.RemoteIpAddress = IPAddress.Parse(remoteIp);
        });
    }

    private async Task<string> GetPageAsync(string path, HttpStatusCode status)
    {
        var response = await Api.Client.GetAsync(path);
        response.StatusCode.ShouldBe(status, path);

        return await response.Content.ReadAsStringAsync();
    }

    private static void ShouldNotBePublic(HttpResponseMessage response)
    {
        Header(response, "Content-Security-Policy").ShouldBeNull();
        Header(response, "Permissions-Policy").ShouldBeNull();
        Header(response, "X-Robots-Tag").ShouldBeNull();
    }

    private static string Header(HttpResponseMessage response, string name)
    {
        return response.Headers.TryGetValues(name, out var values) ? string.Join(", ", values) : null;
    }
}

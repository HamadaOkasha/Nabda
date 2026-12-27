using System.Collections.Generic;
using System.Linq;
using Nabda.SqlTests;
using System.Net.Http.Headers;
using Abp.Auditing;
using Abp.Dependency;
using Castle.MicroKernel.Registration;
using Microsoft.Data.SqlClient;
using Nabda.Captcha;
using Shouldly;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Api.Tests;

[Collection(ApiCollection.Name)]
public class DoctorRegistration_Tests
{
    private const string Service = "/api/services/app/DoctorRegistration/";
    private const string Phone = "01012345678";
    private const string UnknownPhone = "01112345678";
    private const string Password = "Doctor-only-Passw0rd";
    private const string DoctorOfPhone =
        "FROM Doctors d JOIN AbpUsers u ON u.Id = d.UserId WHERE u.PhoneNumber = '+2" + Phone + "'";
    private const string CaptchaToken = "passed-the-check";

    private readonly ApiFixture _api;

    public DoctorRegistration_Tests(ApiFixture api)
    {
        _api = api;
    }

    [Fact]
    public async Task Registration_Over_Http_Should_Need_A_Captcha_Leave_No_Secrets_And_Not_Reveal_Accounts()
    {
        try
        {
            await RegisterOverHttpAsync();
        }
        finally
        {
            _api.Captcha.Accepts = _ => true;
        }
    }

    private async Task RegisterOverHttpAsync()
    {
        _api.Captcha.Accepts = null;
        var codesBefore = await ScalarAsync("SELECT COUNT(*) FROM OtpCodes");
        // As on a real server, where no CAPTCHA provider is chosen yet.
        var refused = await PostAsync("SendOtp", new { phoneNumber = Phone, captchaToken = CaptchaToken });
        refused.GetProperty("success").GetBoolean().ShouldBeFalse();
        ErrorOf(refused).ShouldContain("برنامجًا آليًا"); // Arabic is the default language
        CodesSent().ShouldBeEmpty();
        (await ScalarAsync("SELECT COUNT(*) FROM OtpCodes")).ShouldBe(codesBefore);

        _api.Captcha.Accepts = token => token == CaptchaToken;

        // Audit anonymous calls too, so that what keeps the secrets out is the service itself.
        IocManager.Instance.Resolve<IAuditingConfiguration>().IsEnabledForAnonymousUsers = true;

        // The token of the request is what gets checked.
        foreach (var token in new[] { null, "wrong" })
        {
            ErrorOf(await PostAsync("SendOtp", new { phoneNumber = Phone, captchaToken = token })).ShouldContain("برنامجًا آليًا");
        }

        CodesSent().ShouldBeEmpty();
        (await ScalarAsync("SELECT COUNT(*) FROM OtpCodes")).ShouldBe(codesBefore);

        var sent = (await PostAsync("SendOtp", new { phoneNumber = Phone, captchaToken = CaptchaToken }))
            .GetProperty("result");
        sent.GetProperty("sent").GetBoolean().ShouldBeTrue();
        var reference = sent.GetProperty("reference").GetString();
        var code = Regex.Match(CodesSent().Last(), "[0-9]{6}").Value;

        var verified = await PostAsync("VerifyOtp", new { reference, phoneNumber = Phone, code });
        var proof = verified.GetProperty("result").GetProperty("proof").GetString();

        var specialtyId = await ScalarAsync("SELECT TOP 1 Id FROM Specialties WHERE IsActive = 1 AND IsDeleted = 0");
        var register = new { proof, fullName = "Mona Adel", password = Password, specialtyId };
        (await PostAsync("Register", new { proof, fullName = "Mona Adel", password = "short", specialtyId }))
            .GetProperty("success").GetBoolean().ShouldBeFalse();
        await ShouldSignTheDoctorInAsync(register);
        (await PostAsync("Register", register)).GetProperty("success").GetBoolean().ShouldBeFalse();
        (await ScalarAsync("SELECT COUNT(*) " + DoctorOfPhone)).ShouldBe(1);

        // A control: an audited call does reach the audit log.
        await CallAnAuditedServiceAsAdminAsync();
        var audit = await AuditLogAsync();
        audit.ShouldContain("audit-control");
        foreach (var secret in new[] { Phone.Substring(1), code, proof, Password })
        {
            audit.ShouldNotContain(secret);
        }

        // Without the deletion, the time between two codes would hold back the registered phone.
        await ScalarAsync("DELETE FROM OtpCodes; SELECT 0");
        var registered = await AnswersAsync(Phone);
        var unknown = await AnswersAsync(UnknownPhone);
        registered.ShouldBe(unknown);
    }

    /// <summary>Registering answers like the portal login: an access token and the refresh cookie.</summary>
    private async Task ShouldSignTheDoctorInAsync(object register)
    {
        using var response = await _api.Client.PostAsJsonAsync(Service + "Register", register);
        var session = (await response.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("result").GetProperty("session");

        var cookie = response.Headers.GetValues("Set-Cookie").Single(v => v.StartsWith("nabda_rt_portal="));
        cookie.ShouldContain("httponly");
        cookie.ShouldContain("secure");
        cookie.ShouldContain("samesite=strict");
        cookie.ShouldContain("path=/api/TokenAuth");
        cookie.ShouldNotContain("expires=");

        session.GetProperty("userType").GetString().ShouldBe("Applicant");
        var claims = new JwtSecurityTokenHandler().ReadJwtToken(session.GetProperty("accessToken").GetString()).Claims;
        claims.Single(c => c.Type == "nabda_doctor_id").Value
            .ShouldBe((await ScalarAsync("SELECT d.Id " + DoctorOfPhone)).ToString());

        // The cookie continues the session.
        using var refresh = new HttpRequestMessage(HttpMethod.Post, "/api/TokenAuth/Refresh")
        {
            Content = JsonContent.Create(new { client = "portal" })
        };
        refresh.Headers.Add("X-Nabda-Refresh", "1");
        refresh.Headers.Add("Origin", ApiTestBase.PortalOrigin);
        refresh.Headers.Add("Cookie", cookie.Split(';')[0]);
        using var refreshed = await _api.Client.SendAsync(refresh);
        refreshed.EnsureSuccessStatusCode();
    }

    /// <summary>What someone without the code can see about a phone.</summary>
    private async Task<string> AnswersAsync(string phoneNumber)
    {
        var sent = (await PostAsync("SendOtp", new { phoneNumber, captchaToken = CaptchaToken })).GetProperty("result");
        var reference = sent.GetProperty("reference").GetString();
        var code = Regex.Match(CodesSent().Last(), "[0-9]{6}").Value;
        var wrong = code == "000000" ? "111111" : "000000";
        var verify = await PostAsync("VerifyOtp", new { reference, phoneNumber, code = wrong });

        return $"{sent.GetProperty("sent")} {sent.GetProperty("resendAfterSeconds")} " +
               $"{verify.GetProperty("success")} {verify.GetProperty("error")}";
    }

    private async Task<JsonElement> PostAsync(string method, object input)
    {
        using var response = await _api.Client.PostAsJsonAsync(Service + method, input);

        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static string ErrorOf(JsonElement response)
    {
        return response.GetProperty("error").GetProperty("message").GetString();
    }

    private async Task CallAnAuditedServiceAsAdminAsync()
    {
        using var login = await _api.Client.PostAsJsonAsync(
            "/api/TokenAuth/PortalLogin", new { login = "admin", password = ApiFixture.Password });
        var token = (await login.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("result").GetProperty("accessToken").GetString();

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/services/app/User/GetAll?Keyword=audit-control");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await _api.Client.SendAsync(request);
        response.EnsureSuccessStatusCode();
    }

    private static IEnumerable<string> CodesSent()
    {
        return IocManager.Instance.Resolve<SmsScript>().Sent
            .Where(m => m.Recipient == "+2" + Phone || m.Recipient == "+2" + UnknownPhone)
            .Select(m => m.Body);
    }

    private async Task<string> AuditLogAsync()
    {
        var rows = new List<string>();
        await using var connection = new SqlConnection(_api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("SELECT * FROM AbpAuditLogs", connection);
        await using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            var values = new object[reader.FieldCount];
            reader.GetValues(values);
            // Times and identifiers are left out: six digits can turn up in them by chance.
            rows.Add(string.Join("|", values.OfType<string>()));
        }

        return string.Join("\n", rows);
    }

    private async Task<int> ScalarAsync(string sql)
    {
        await using var connection = new SqlConnection(_api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);

        return (int)await command.ExecuteScalarAsync();
    }
}

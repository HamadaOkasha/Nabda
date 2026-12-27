using Abp.Dependency;
using Abp.Domain.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nabda.Authentication;
using Nabda.Authorization.Login;
using Nabda.Authorization.Users;
using Nabda.Notifications;
using Nabda.Outbox;
using Nabda.SqlTests;
using Shouldly;
using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Api.Tests;

[Collection(ApiCollection.Name)]
public class PasswordReset_Tests : ApiTestBase
{
    private const string NewPassword = "Brand-new-Passw0rd";

    public PasswordReset_Tests(ApiFixture api)
        : base(api)
    {
    }

    private static SmsScript Sms => IocManager.Instance.Resolve<SmsScript>();

    [Fact]
    public async Task A_Portal_Reset_Should_Change_Every_Active_Portal_Account_And_End_Their_Sessions()
    {
        var first = await CreateTenantAsync();
        var second = await CreateTenantAsync();
        var third = await CreateTenantAsync();
        var phone = NewPhone();
        var doctor = await CreateUserAsync(first.Id, UserType.Doctor, phone);
        var receptionist = await CreateUserAsync(second.Id, UserType.Receptionist, phone);
        var applicant = await CreateUserAsync(null, UserType.Applicant, phone);
        var inactive = await CreateUserAsync(third.Id, UserType.Doctor, phone, isActive: false);
        var patient = await CreatePatientAsync(phone);

        using var login = await PortalLoginAsync(phone);
        var ticket = (await ResultAsync(login)).GetProperty("ticket").GetString();
        using var selected = await PostAsync("SelectClinic", new { ticket, accountId = doctor.Id });
        var session = Cookie(selected);

        // Locked out before the reset
        for (var i = 0; i < 5; i++)
        {
            (await StatusOfLoginAsync(phone, "Wrong-passw0rd")).ShouldNotBe(HttpStatusCode.OK);
        }

        (await StatusOfLoginAsync(phone, Password)).ShouldNotBe(HttpStatusCode.OK);

        var before = await UsersAsync(doctor, receptionist, applicant, inactive, patient);
        using var log = new LogCapture();
        var (code, proof) = await ProofAsync(phone, "portal");

        (await SetPasswordAsync("portal", proof, NewPassword)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var after = await UsersAsync(doctor, receptionist, applicant, inactive, patient);
        for (var i = 0; i < 3; i++)
        {
            after[i].Password.ShouldNotBe(before[i].Password);
            after[i].SecurityStamp.ShouldNotBe(before[i].SecurityStamp);
            after[i].AccessFailedCount.ShouldBe(0);
            after[i].LockoutEndDateUtc.ShouldBeNull();
        }

        after[3].Password.ShouldBe(before[3].Password);
        after[3].SecurityStamp.ShouldBe(before[3].SecurityStamp);
        after[4].Password.ShouldBe(before[4].Password);

        (await RefreshAsync(session)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await StatusOfLoginAsync(phone, Password)).ShouldNotBe(HttpStatusCode.OK);
        using var again = await PortalLoginAsync(phone, NewPassword);
        (await ResultAsync(again)).GetProperty("clinics").GetArrayLength().ShouldBe(3);

        var notice = await NoticeAsync(phone);
        notice.ShouldContain("كلمة مرور"); // Arabic is the default language
        notice.ShouldNotContain(NewPassword);
        notice.ShouldNotContain("Clinic");
        Sms.Sent.Count(m => m.Recipient == "+2" + phone && !Regex.IsMatch(m.Body, "\\d{6}")).ShouldBe(1);

        await ShouldNotBeRecordedAsync(log, phone.Substring(1), code, proof, NewPassword);
    }

    [Fact]
    public async Task A_Patient_Reset_Should_Change_Only_The_Patient_Account()
    {
        var tenant = await CreateTenantAsync();
        var phone = NewPhone();
        var doctor = await CreateUserAsync(tenant.Id, UserType.Doctor, phone);
        await CreatePatientAsync(phone);

        var (_, proof) = await ProofAsync(phone, "patient");
        (await SetPasswordAsync("patient", proof, NewPassword)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await PostAsync("PatientLogin", new { phone, password = NewPassword })).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await StatusOfLoginAsync(phone, Password)).ShouldBe(HttpStatusCode.OK);
        (await StatusOfLoginAsync(phone, NewPassword)).ShouldNotBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_Phone_Without_An_Account_Should_Get_The_Same_Answers()
    {
        var tenant = await CreateTenantAsync();
        var known = NewPhone();
        var unknown = NewPhone();
        await CreateUserAsync(tenant.Id, UserType.Doctor, known);

        var shapes = new string[2];
        foreach (var (phone, i) in new[] { known, unknown }.Select((p, i) => (p, i)))
        {
            var result = await ResultAsync(await RequestAsync(phone, "portal"));
            shapes[i] = string.Join(",", result.EnumerateObject().Select(p => p.Name)) +
                        result.GetProperty("resendAfterSeconds").GetInt32();

            var proof = await VerifyAsync(result.GetProperty("reference").GetGuid(), phone, "portal", CodeFor(phone));
            var done = await SetPasswordAsync("portal", (await ResultAsync(proof)).GetProperty("proof").GetString(), NewPassword);
            done.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        shapes[0].ShouldBe(shapes[1]);
    }

    [Fact]
    public async Task A_Code_And_A_Proof_Should_Work_Only_For_Their_Own_Purpose()
    {
        var phone = NewPhone();
        await CreatePatientAsync(phone);
        var reference = (await ResultAsync(await RequestAsync(phone, "portal"))).GetProperty("reference").GetGuid();
        var code = CodeFor(phone);

        (await VerifyAsync(reference, phone, "patient", code)).StatusCode.ShouldNotBe(HttpStatusCode.OK);

        var proof = (await ResultAsync(await VerifyAsync(reference, phone, "portal", code))).GetProperty("proof").GetString();
        (await SetPasswordAsync("patient", proof, NewPassword)).StatusCode.ShouldNotBe(HttpStatusCode.OK);
        (await PostAsync("PatientLogin", new { phone, password = Password })).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SetPasswordAsync("portal", proof, NewPassword)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_Refused_Password_Should_Leave_The_Proof_Usable_And_A_Used_Proof_Should_Not_Work()
    {
        var tenant = await CreateTenantAsync();
        var phone = NewPhone();
        await CreateUserAsync(tenant.Id, UserType.Doctor, phone);
        var (_, proof) = await ProofAsync(phone, "portal");

        (await SetPasswordAsync("portal", proof, "short")).StatusCode.ShouldNotBe(HttpStatusCode.OK);
        (await SetPasswordAsync("portal", proof, NewPassword)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SetPasswordAsync("portal", proof, "Another-Passw0rd")).StatusCode.ShouldNotBe(HttpStatusCode.OK);
        (await StatusOfLoginAsync(phone, NewPassword)).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Parallel_Uses_Of_One_Proof_Should_Succeed_Once()
    {
        var tenant = await CreateTenantAsync();
        var phone = NewPhone();
        await CreateUserAsync(tenant.Id, UserType.Doctor, phone);
        var (_, proof) = await ProofAsync(phone, "portal");

        var responses = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(i => SetPasswordAsync("portal", proof, NewPassword + i)));

        responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        var winner = Array.FindIndex(responses, r => r.StatusCode == HttpStatusCode.OK);
        (await StatusOfLoginAsync(phone, NewPassword + winner)).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Without_A_Captcha_Provider_No_Code_Should_Be_Sent_Outside_Development()
    {
        var guard = (SwitchablePasswordResetGuard)Api.Services.GetRequiredService<IPasswordResetGuard>();
        var phone = NewPhone();
        guard.AllowAll = false;
        try
        {
            (await RequestAsync(phone, "portal")).StatusCode.ShouldNotBe(HttpStatusCode.OK);
        }
        finally
        {
            guard.AllowAll = true;
        }

        Sms.Sent.ShouldNotContain(m => m.Recipient == "+2" + phone);
    }

    [Fact]
    public async Task A_WhatsApp_Code_Should_Be_Sent_By_Sms_Once_With_One_Refusal_For_Everything_Else()
    {
        var settings = IocManager.Instance.Resolve<NotificationSettings>();
        var whatsApp = IocManager.Instance.Resolve<WhatsAppScript>();
        var phone = NewPhone();
        settings.WhatsAppProvider = "Scripted";
        try
        {
            var requested = await ResultAsync(await RequestAsync(phone, "portal"));
            requested.GetProperty("channel").GetString().ShouldBe("whatsapp");
            requested.GetProperty("canSendBySms").GetBoolean().ShouldBeTrue();
            var reference = requested.GetProperty("reference").GetGuid();
            var code = Regex.Match(whatsApp.Sent.Last(m => m.Recipient == "+2" + phone).Body, "\\d{6}").Value;

            var early = await RefusalAsync(await SendBySmsAsync(reference, phone));
            var unknown = await RefusalAsync(await SendBySmsAsync(Guid.NewGuid(), phone));
            var otherPhone = await RefusalAsync(await SendBySmsAsync(reference, NewPhone()));
            unknown.ShouldBe(early);
            otherPhone.ShouldBe(early);
            Sms.Sent.ShouldNotContain(m => m.Recipient == "+2" + phone);

            // Past the resend wait
            await using (var connection = new Microsoft.Data.SqlClient.SqlConnection(Api.ConnectionString))
            {
                await connection.OpenAsync();
                await using var command = new Microsoft.Data.SqlClient.SqlCommand(
                    "UPDATE OtpCodes SET CreationTime = DATEADD(second, -61, CreationTime) WHERE PublicId = @id", connection);
                command.Parameters.AddWithValue("@id", reference);
                (await command.ExecuteNonQueryAsync()).ShouldBe(1);
            }

            (await SendBySmsAsync(reference, phone)).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await RefusalAsync(await SendBySmsAsync(reference, phone))).ShouldBe(early);
            CodeFor(phone).ShouldBe(code);
            Sms.Sent.Count(m => m.Recipient == "+2" + phone).ShouldBe(1);
        }
        finally
        {
            settings.WhatsAppProvider = "Disabled";
        }
    }

    private Task<HttpResponseMessage> SendBySmsAsync(Guid reference, string phone)
    {
        return PostAsync("/api/PasswordReset/SendCodeBySms", new { client = "portal", reference, phone });
    }

    private static async Task<string> RefusalAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldNotBe(HttpStatusCode.OK);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        return body.RootElement.GetProperty("error").GetProperty("message").GetString();
    }

    private Task<User> CreatePatientAsync(string phone)
    {
        return CreateUserAsync(null, UserType.Patient, phone, userName: PasswordLoginManager.GetPatientUserName("+2" + phone));
    }

    private Task<HttpResponseMessage> RequestAsync(string phone, string client)
    {
        return PostAsync("/api/PasswordReset/RequestCode", new { client, phone });
    }

    private Task<HttpResponseMessage> VerifyAsync(Guid reference, string phone, string client, string code)
    {
        return PostAsync("/api/PasswordReset/VerifyCode", new { client, reference, phone, code });
    }

    private Task<HttpResponseMessage> SetPasswordAsync(string client, string proof, string newPassword)
    {
        return PostAsync("/api/PasswordReset/SetPassword", new { client, proof, newPassword });
    }

    private async Task<(string Code, string Proof)> ProofAsync(string phone, string client)
    {
        var reference = (await ResultAsync(await RequestAsync(phone, client))).GetProperty("reference").GetGuid();
        var code = CodeFor(phone);
        var verified = await ResultAsync(await VerifyAsync(reference, phone, client, code));

        return (code, verified.GetProperty("proof").GetString());
    }

    private static string CodeFor(string phone)
    {
        return Sms.Sent.Where(m => m.Recipient == "+2" + phone)
            .Select(m => Regex.Match(m.Body, "\\d{6}"))
            .Last(m => m.Success).Value;
    }

    /// <summary>The message the outbox worker sends, which runs every few seconds.</summary>
    private static async Task<string> NoticeAsync(string phone)
    {
        for (var i = 0; i < 200; i++)
        {
            var notice = Sms.Sent.FirstOrDefault(m => m.Recipient == "+2" + phone && !Regex.IsMatch(m.Body, "\\d{6}"));
            if (notice != null)
            {
                return notice.Body;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException("No notice was sent.");
    }

    private async Task<HttpStatusCode> StatusOfLoginAsync(string login, string password)
    {
        using var response = await PortalLoginAsync(login, password);
        return response.StatusCode;
    }

    private Task<User[]> UsersAsync(params User[] users)
    {
        return InUnitOfWorkAsync(async services =>
        {
            var repository = services.GetRequiredService<IRepository<User, long>>();
            var result = new User[users.Length];
            var unitOfWork = services.GetRequiredService<Abp.Domain.Uow.IUnitOfWorkManager>().Current;
            for (var i = 0; i < users.Length; i++)
            {
                using (unitOfWork.SetTenantId(users[i].TenantId))
                {
                    var id = users[i].Id;
                    result[i] = await (await repository.GetAllAsync()).AsNoTracking().SingleAsync(u => u.Id == id);
                }
            }

            return result;
        });
    }

    /// <summary>Neither the audit log, the login attempts, the outbox nor the log files may hold these.</summary>
    private async Task ShouldNotBeRecordedAsync(LogCapture log, params string[] secrets)
    {
        await using var connection = new Microsoft.Data.SqlClient.SqlConnection(Api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new Microsoft.Data.SqlClient.SqlCommand(
            @"SELECT
                (SELECT * FROM AbpAuditLogs FOR JSON PATH),
                (SELECT * FROM AbpUserLoginAttempts FOR JSON PATH),
                (SELECT * FROM OutboxMessages FOR JSON PATH)", connection);
        await using var reader = await command.ExecuteReaderAsync();
        (await reader.ReadAsync()).ShouldBeTrue();
        var stored = string.Concat(Enumerable.Range(0, 3).Select(i => reader.IsDBNull(i) ? "" : reader.GetString(i)));

        stored.ShouldContain("PasswordChanged");
        log.Text.ShouldContain("Sms sent with"); // So that the checks below look at something
        foreach (var secret in secrets)
        {
            stored.ShouldNotContain(secret);
            log.Text.ShouldNotContain(secret);
        }
    }
}

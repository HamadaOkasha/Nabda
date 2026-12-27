using Abp.Domain.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nabda.Authorization.Users;
using Nabda.Doctors;
using Nabda.Geography;
using Shouldly;
using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Api.Tests;

/// <summary>The way of a doctor from registration to a clinic that takes bookings, with nothing replaced.</summary>
[Collection(ApiCollection.Name)]
public class ClinicActivation_Tests : ApiTestBase
{
    private const string Services = "/api/services/app/";

    public ClinicActivation_Tests(ApiFixture api)
        : base(api)
    {
    }

    [Fact]
    public async Task A_Doctor_Should_Become_A_Clinic_That_Can_Be_Booked()
    {
        var (userId, token) = await CreateDoctorAsync();
        var phone = "0" + (await UserAsync(userId)).PhoneNumber.Substring(3);
        var staff = await TokenAsync(await PortalLoginAsync("admin"));

        // Setup and documents
        var geoUnitId = await InUnitOfWorkAsync(services => services.GetRequiredService<IRepository<GeoUnit>>().GetAll()
            .Where(u => u.Level == GeoLevel.Markaz && u.IsActive).Select(u => u.Id).FirstAsync());
        var branchId = Id(await CallAsync(token, "Branch/Create", new { name = "b", address = "a", geoUnitId }));
        await CallAsync(token, "Branch/Publish", new { id = branchId });
        var serviceId = Id(await CallAsync(token, "Service/Create", new { nameAr = "كشف", type = 1, price = 200, durationMinutes = 15 }));
        await CallAsync(token, "Service/SetBranches", new { id = serviceId, branchIds = new[] { branchId } });
        await UploadAsync(token, DocumentType.PracticeLicense, "LIC-" + userId);
        await UploadAsync(token, DocumentType.SyndicateCard, "SYN-" + userId);
        await UploadAsync(token, DocumentType.GraduationCertificate);
        await CallAsync(token, "DoctorApplication/AcceptAgreement", new { version = DataProcessingAgreement.CurrentVersion });
        (await CallAsync(token, "DoctorApplication/RequestPublish", new { })).GetProperty("submitted").GetBoolean().ShouldBeTrue();

        // Licence review
        var applicationId = await ApplicationIdAsync(userId);
        var review = await GetAsync(staff, "DoctorReview/Get?id=" + applicationId);
        await CallAsync(staff, "DoctorReview/AcceptApplication", new { id = applicationId, rowVersion = Text(review, "rowVersion") });

        // Payment
        var name = Guid.NewGuid().ToString("N");
        var plan = await CallAsync(staff, "Plan/Create", new { nameAr = name, nameEn = name, monthlyPrice = 300, maxBranches = 2, maxReceptionists = 1 });
        plan.GetProperty("maxBranches").GetInt32().ShouldBe(2);
        var planId = Id(plan);
        var clinic = await ClinicAsync(staff, applicationId, stage: 1);
        var activate = new
        {
            applicationId, rowVersion = Text(clinic, "applicationRowVersion"), planId,
            payment = new { months = 1, method = 1, amount = 300, paidOn = DateTime.UtcNow.AddDays(-1).ToString("yyyy-MM-dd") }
        };
        foreach (var other in new[] { token, await StaffWithoutPermissionAsync() })
        {
            (await SendAsync(HttpMethod.Post, Services + "ClinicActivation/Activate", other, JsonContent.Create(activate)))
                .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await SendAsync(HttpMethod.Get, Services + "ClinicActivation/GetAll", other)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await SendAsync(HttpMethod.Get, Services + "Plan/GetAll", other)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        await CallAsync(staff, "ClinicActivation/Activate", activate);

        // The old session no longer reaches the setup. The same phone and password open the clinic.
        (await SendAsync(HttpMethod.Get, Services + "Branch/GetAll", token)).IsSuccessStatusCode.ShouldBeFalse();
        var login = await ResultAsync(await PortalLoginAsync(phone));
        var clinicToken = login.GetProperty("accessToken").GetString();
        Id((await GetAsync(clinicToken, "Branch/GetAll")).GetProperty("items")[0]).ShouldBe(branchId);
        var subscription = await GetAsync(clinicToken, "Subscription/Get");
        subscription.GetProperty("stage").GetInt32().ShouldBe(2);
        subscription.GetProperty("maxBranches").GetInt32().ShouldBe(2);

        // Final approval opens the bookings
        var availability = $"Availability/Get?branchId={branchId}&serviceId={serviceId}" +
            $"&from={DateTime.UtcNow.AddDays(2):yyyy-MM-dd}&to={DateTime.UtcNow.AddDays(3):yyyy-MM-dd}&channel=1";
        (await GetAsync(clinicToken, availability)).GetProperty("notBookableReason").ValueKind.ShouldBe(JsonValueKind.Number);
        clinic = await ClinicAsync(staff, applicationId, stage: 2);
        await CallAsync(staff, "ClinicActivation/Approve", new { applicationId, rowVersion = Text(clinic, "applicationRowVersion"), title = 1 });
        (await GetAsync(clinicToken, availability)).GetProperty("notBookableReason").ValueKind.ShouldBe(JsonValueKind.Null);
        clinic = await ClinicAsync(staff, applicationId, stage: 3);
        clinic.GetProperty("periodEnd").GetString().ShouldNotBeNull();

        // The plan allows one receptionist, also when two are added at once
        var adds = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => SendAsync(HttpMethod.Post, Services + "Staff/Create", clinicToken,
            JsonContent.Create(new { name = "Mona", phoneNumber = NewPhone(), password = Password, permissions = Array.Empty<string>() }))));
        var added = (await ResultAsync(adds.Single(a => a.IsSuccessStatusCode))).GetProperty("id").GetInt64();
        (await SendAsync(HttpMethod.Delete, Services + "Staff/Delete?id=" + added, clinicToken)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // A receptionist signs in, sees only what was given, and is refused at once when disabled
        var receptionPhone = NewPhone();
        var staffId = (await CallAsync(clinicToken, "Staff/Create", new
        {
            name = "Sara", phoneNumber = receptionPhone, password = Password, permissions = new[] { "Clinic.Appointments.Create" }
        })).GetProperty("id").GetInt64();
        var reception = await TokenAsync(await PortalLoginAsync(receptionPhone));
        await GetAsync(reception, availability);
        (await SendAsync(HttpMethod.Get, Services + "Staff/GetAll", reception)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Get, Services + "Subscription/Get", reception)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var cookie = Cookie(await PortalLoginAsync(receptionPhone));
        (await SendAsync(HttpMethod.Post, Services + "Staff/SetPassword", clinicToken,
            JsonContent.Create(new { id = staffId, newPassword = Password }))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await RefreshAsync(cookie)).IsSuccessStatusCode.ShouldBeFalse();
        cookie = Cookie(await PortalLoginAsync(receptionPhone));
        await CallAsync(clinicToken, "Staff/Deactivate", new { id = staffId });
        (await RefreshAsync(cookie)).IsSuccessStatusCode.ShouldBeFalse();
        (await SendAsync(HttpMethod.Get, Services + availability, reception)).IsSuccessStatusCode.ShouldBeFalse();
        (await PortalLoginAsync(receptionPhone)).IsSuccessStatusCode.ShouldBeFalse();

        // Renewal, then suspension
        await CallAsync(staff, "ClinicActivation/Renew", new
        {
            subscriptionId = clinic.GetProperty("subscriptionId").GetInt32(),
            rowVersion = Text(clinic, "subscriptionRowVersion"),
            activate.payment
        });
        await CallAsync(staff, "ClinicActivation/Suspend", new { doctorId = clinic.GetProperty("doctorId").GetInt32(), reason = "Test" });
        (await SendAsync(HttpMethod.Post, Services + "Branch/Create", clinicToken,
            JsonContent.Create(new { name = "c", address = "a", geoUnitId }))).IsSuccessStatusCode.ShouldBeFalse();
        (await GetAsync(clinicToken, availability)).GetProperty("notBookableReason").ValueKind.ShouldBe(JsonValueKind.Number);
        await ClinicAsync(staff, applicationId, stage: 3);

        // A clinic with payments is never deleted
        var tenantId = (await UserInClinicAsync(userId)).TenantId;
        (await SendAsync(HttpMethod.Delete, Services + "Tenant/Delete?id=" + tenantId, staff)).IsSuccessStatusCode.ShouldBeFalse();
        (await GetAsync(clinicToken, "Subscription/Get")).GetProperty("stage").GetInt32().ShouldBe(3);
    }

    private Task<User> UserInClinicAsync(long userId)
    {
        return InUnitOfWorkAsync(services => services.GetRequiredService<IRepository<User, long>>().GetAll()
            .IgnoreQueryFilters().SingleAsync(u => u.Id == userId));
    }

    private async Task<string> StaffWithoutPermissionAsync()
    {
        return await TokenAsync(await PortalLoginAsync((await CreateUserAsync(null, UserType.PlatformStaff)).UserName));
    }

    private Task<User> UserAsync(long userId)
    {
        return InUnitOfWorkAsync(services => services.GetRequiredService<IRepository<User, long>>().GetAsync(userId));
    }

    private Task<int> ApplicationIdAsync(long userId)
    {
        return InUnitOfWorkAsync(async services =>
        {
            var doctor = await services.GetRequiredService<IRepository<Doctor>>().SingleAsync(d => d.UserId == userId);
            return (await services.GetRequiredService<IRepository<DoctorApplication>>()
                .SingleAsync(a => a.DoctorId == doctor.Id)).Id;
        });
    }

    private async Task<JsonElement> ClinicAsync(string token, int applicationId, int stage)
    {
        var page = await GetAsync(token, $"ClinicActivation/GetAll?stage={stage}&keyword=test&maxResultCount=100");

        return page.GetProperty("items").EnumerateArray()
            .Single(c => c.GetProperty("applicationId").GetInt32() == applicationId);
    }

    private async Task<JsonElement> CallAsync(string token, string method, object body)
    {
        return await ResultAsync(await SendAsync(HttpMethod.Post, Services + method, token, JsonContent.Create(body)));
    }

    private async Task<JsonElement> GetAsync(string token, string url)
    {
        return await ResultAsync(await SendAsync(HttpMethod.Get, Services + url, token));
    }

    private static int Id(JsonElement result) => result.GetProperty("id").GetInt32();

    private static string Text(JsonElement result, string name) => result.GetProperty(name).GetString();

    private async Task UploadAsync(string token, DocumentType type, string number = null)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(((int)type).ToString()), "type" },
            { new ByteArrayContent(Encoding.ASCII.GetBytes("%PDF-1.7\n%%EOF")), "file", "a.pdf" }
        };
        if (number != null)
        {
            form.Add(new StringContent(number), "number");
            form.Add(new StringContent(DateTime.UtcNow.AddYears(1).ToString("yyyy-MM-dd")), "expiryDate");
        }

        await ResultAsync(await SendAsync(HttpMethod.Post, "/api/DoctorUpload/Document", token, form));
    }
}

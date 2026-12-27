using Abp.Domain.Repositories;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Nabda.Authorization.Login;
using Nabda.Authorization.Users;
using Nabda.Doctors;
using Nabda.Specialties;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Api.Tests;

[Collection(ApiCollection.Name)]
public class DoctorApplication_Tests : ApiTestBase
{
    private const string Service = "/api/services/app/DoctorApplication/";
    private const string LicenseNumber = "LIC-55501234";
    private const string SyndicateNumber = "SYN-77709876";

    public DoctorApplication_Tests(ApiFixture api)
        : base(api)
    {
    }

    [Fact]
    public async Task Files_Should_Open_Only_For_The_Doctor_And_Later_The_Reviewer_And_The_Clinic()
    {
        var doctor = await CreateDoctorAsync();
        var license = await UploadAsync(doctor.Token, DocumentType.PracticeLicense, LicenseNumber);
        await UploadAsync(doctor.Token, DocumentType.SyndicateCard, SyndicateNumber);
        await UploadAsync(doctor.Token, DocumentType.GraduationCertificate);
        var photo = await UploadPhotoAsync(doctor.Token);

        var other = await CreateDoctorAsync();
        var patientPhone = NewPhone();
        await CreateUserAsync(null, UserType.Patient, patientPhone,
            userName: PasswordLoginManager.GetPatientUserName("+2" + patientPhone));
        var patient = await TokenAsync(await PostAsync("PatientLogin", new { phone = patientPhone, password = Password }));
        var tenant = await CreateTenantAsync();
        var receptionist = await SignInAsync(tenant.Id, UserType.Receptionist);
        var reviewer = await TokenAsync(await PortalLoginAsync("admin"));
        var staff = await CreateUserAsync(null, UserType.PlatformStaff);
        var staffWithoutPermission = await TokenAsync(await PortalLoginAsync(staff.UserName));

        foreach (var file in new[] { license, photo })
        {
            (await DownloadAsync(file, doctor.Token)).ShouldBe(HttpStatusCode.OK);
            (await DownloadAsync(file, null)).ShouldBe(HttpStatusCode.Unauthorized);
            foreach (var token in new[] { other.Token, patient, receptionist, staffWithoutPermission })
            {
                (await DownloadAsync(file, token)).ShouldBe(HttpStatusCode.NotFound);
            }
        }

        // A reviewer sees the documents once they are sent.
        (await DownloadAsync(license, reviewer)).ShouldBe(HttpStatusCode.NotFound);
        (await DownloadAsync(photo, reviewer)).ShouldBe(HttpStatusCode.OK);
        await ResultAsync(await SendAsync(HttpMethod.Post, Service + "AcceptAgreement", doctor.Token,
            JsonContent.Create(new { version = DataProcessingAgreement.CurrentVersion })));
        (await ResultAsync(await SendAsync(HttpMethod.Post, Service + "RequestPublish", doctor.Token)))
            .GetProperty("submitted").GetBoolean().ShouldBeTrue();
        (await DownloadAsync(license, reviewer)).ShouldBe(HttpStatusCode.OK);
        (await DownloadAsync(license, staffWithoutPermission)).ShouldBe(HttpStatusCode.NotFound);

        // After payment: the Doctor account of the doctor's clinic, never its receptionist.
        var clinicDoctor = await SignInAsync(tenant.Id, UserType.Doctor);
        var otherClinicDoctor = await SignInAsync((await CreateTenantAsync()).Id, UserType.Doctor);
        (await DownloadAsync(license, clinicDoctor)).ShouldBe(HttpStatusCode.NotFound);
        await InUnitOfWorkAsync(async services =>
        {
            var doctors = services.GetRequiredService<IRepository<Doctor>>();
            (await doctors.SingleAsync(d => d.UserId == doctor.UserId)).TenantId = tenant.Id;
            return true;
        });
        (await DownloadAsync(license, clinicDoctor)).ShouldBe(HttpStatusCode.OK);
        (await DownloadAsync(license, otherClinicDoctor)).ShouldBe(HttpStatusCode.NotFound);
        (await DownloadAsync(license, receptionist)).ShouldBe(HttpStatusCode.NotFound);

        // The application itself: each doctor their own, and nobody else any.
        var mine = await ResultAsync(await SendAsync(HttpMethod.Get, Service + "Get", other.Token));
        mine.GetProperty("documents").GetArrayLength().ShouldBe(0);
        foreach (var token in new[] { patient, receptionist, reviewer })
        {
            using var response = await SendAsync(HttpMethod.Get, Service + "Get", token);
            response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
            using var upload = await SendAsync(HttpMethod.Post, "/api/DoctorUpload/Photo", token, FileForm());
            upload.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }
    }

    [Fact]
    public async Task The_Audit_Log_Should_Hold_No_Document_Numbers_Or_Personal_Data()
    {
        var doctor = await CreateDoctorAsync();
        var specialtyId = await InUnitOfWorkAsync(async services =>
            (await services.GetRequiredService<IRepository<Specialty>>().FirstOrDefaultAsync(s => s.IsActive)).Id);
        var profile = new
        {
            fullName = "Audited Secretname",
            specialtyId,
            requestedTitle = 1,
            yearsOfExperience = 7,
            qualifications = "Secret-qualification",
            bio = "Secret-biography",
            contactEmail = "secret.address@example.test"
        };

        await ResultAsync(await SendAsync(
            HttpMethod.Post, Service + "UpdateProfile", doctor.Token, JsonContent.Create(profile), put: true));
        await UploadAsync(doctor.Token, DocumentType.PracticeLicense, LicenseNumber + "-A");
        await UploadAsync(doctor.Token, DocumentType.SyndicateCard, SyndicateNumber + "-A");
        await UploadPhotoAsync(doctor.Token);
        await ResultAsync(await SendAsync(HttpMethod.Get, Service + "Get", doctor.Token));
        await ResultAsync(await SendAsync(HttpMethod.Post, Service + "RequestPublish", doctor.Token));
        // A refused request is not audited either.
        await SendAsync(HttpMethod.Post, Service + "UpdateProfile", doctor.Token,
            JsonContent.Create(new { fullName = "Audited Secretname", specialtyId = -1 }), put: true);

        // A control: an audited call of a signed-in user does reach the log.
        var admin = await TokenAsync(await PortalLoginAsync("admin"));
        await ResultAsync(await SendAsync(HttpMethod.Get, "/api/services/app/Specialty/GetAll", admin));

        var audit = await AuditLogAsync();
        audit.ShouldContain("SpecialtyAppService");
        audit.ShouldNotContain("DoctorApplicationAppService");
        audit.ShouldNotContain("DoctorUploadController");
        foreach (var secret in new[]
                 {
                     LicenseNumber, SyndicateNumber, "Secretname", "Secret-qualification", "Secret-biography",
                     "secret.address"
                 })
        {
            audit.ShouldNotContain(secret);
        }
    }

    [Fact]
    public async Task Only_A_Reviewer_Should_See_And_Decide_What_Waits()
    {
        const string review = "/api/services/app/DoctorReview/";
        var doctor = await CreateDoctorAsync();
        await UploadAsync(doctor.Token, DocumentType.PracticeLicense, "LIC-REVIEW-1");
        await UploadAsync(doctor.Token, DocumentType.SyndicateCard, "SYN-REVIEW-1");
        await UploadAsync(doctor.Token, DocumentType.GraduationCertificate);
        await ResultAsync(await SendAsync(HttpMethod.Post, Service + "AcceptAgreement", doctor.Token,
            JsonContent.Create(new { version = DataProcessingAgreement.CurrentVersion })));
        var applicationId = await InUnitOfWorkAsync(async services =>
        {
            var doctorId = (await services.GetRequiredService<IRepository<Doctor>>()
                .SingleAsync(d => d.UserId == doctor.UserId)).Id;
            return (await services.GetRequiredService<IRepository<DoctorApplication>>()
                .SingleAsync(a => a.DoctorId == doctorId)).Id;
        });
        var reviewer = await TokenAsync(await PortalLoginAsync("admin"));
        var staff = await CreateUserAsync(null, UserType.PlatformStaff);
        var staffWithoutPermission = await TokenAsync(await PortalLoginAsync(staff.UserName));

        // A draft is not the reviewer's to read
        using (var draft = await SendAsync(HttpMethod.Get, review + "Get?id=" + applicationId, reviewer))
        {
            draft.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }

        await ResultAsync(await SendAsync(HttpMethod.Post, Service + "RequestPublish", doctor.Token));

        foreach (var token in new[] { doctor.Token, staffWithoutPermission })
        {
            foreach (var (method, url) in new[]
                     {
                         (HttpMethod.Get, "GetWaiting"), (HttpMethod.Get, "Get?id=" + applicationId),
                         (HttpMethod.Post, "AcceptApplication")
                     })
            {
                using var refused = await SendAsync(method, review + url, token,
                    method == HttpMethod.Post ? JsonContent.Create(new { id = applicationId, rowVersion = "AAAA" }) : null);
                refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            }
        }

        (await WaitingAsync(reviewer, applicationId)).ShouldBe(new[] { 1 });
        var detail = await ResultAsync(await SendAsync(HttpMethod.Get, review + "Get?id=" + applicationId, reviewer));
        detail.GetProperty("documents").GetArrayLength().ShouldBe(3);
        detail.GetProperty("missingRequirements").GetArrayLength().ShouldBe(0);
        detail.GetProperty("history").GetArrayLength().ShouldBe(1);
        await ResultAsync(await SendAsync(HttpMethod.Post, review + "AcceptApplication", reviewer,
            JsonContent.Create(new { id = applicationId, rowVersion = detail.GetProperty("rowVersion").GetString() })));
        (await WaitingAsync(reviewer, applicationId)).ShouldBeEmpty();

        // After publishing: a renewal and a change of the page wait on their own
        await UploadAsync(doctor.Token, DocumentType.SyndicateCard, "SYN-REVIEW-2");
        await ResultAsync(await SendAsync(HttpMethod.Post, Service + "RequestProfileChange", doctor.Token,
            JsonContent.Create(new { fullName = "Changed Name" })));
        (await WaitingAsync(reviewer, applicationId)).ShouldBe(new[] { 2, 3 }, ignoreOrder: true);
        (await ResultAsync(await SendAsync(HttpMethod.Get, Service + "Get", doctor.Token)))
            .GetProperty("lastProfileChange").GetProperty("newName").GetString().ShouldBe("Changed Name");

        var change = (await ResultAsync(await SendAsync(HttpMethod.Get, review + "Get?id=" + applicationId, reviewer)))
            .GetProperty("profileChange");
        await ResultAsync(await SendAsync(HttpMethod.Post, review + "RejectProfileChange", reviewer, JsonContent.Create(new
        {
            id = change.GetProperty("id").GetInt64(),
            rowVersion = change.GetProperty("rowVersion").GetString(),
            reason = "Not on the licence"
        })));
        (await WaitingAsync(reviewer, applicationId)).ShouldBe(new[] { 2 });
    }

    private async Task<List<int>> WaitingAsync(string token, int applicationId)
    {
        var page = await ResultAsync(await SendAsync(
            HttpMethod.Get, "/api/services/app/DoctorReview/GetWaiting?maxResultCount=100", token));

        return page.GetProperty("items").EnumerateArray()
            .Where(i => i.GetProperty("applicationId").GetInt32() == applicationId)
            .Select(i => i.GetProperty("kind").GetInt32())
            .ToList();
    }

    private async Task<(long UserId, string Token)> CreateDoctorAsync()
    {
        var phone = NewPhone();
        var user = await CreateUserAsync(null, UserType.Applicant, phone);
        await InUnitOfWorkAsync(async services =>
        {
            var specialty = await services.GetRequiredService<IRepository<Specialty>>()
                .FirstOrDefaultAsync(s => s.IsActive);
            var doctorId = await services.GetRequiredService<IRepository<Doctor>>().InsertAndGetIdAsync(new Doctor
            {
                UserId = user.Id,
                Slug = "t-" + Guid.NewGuid().ToString("N"),
                FullName = "Test Doctor",
                NormalizedName = "test doctor",
                SpecialtyId = specialty.Id
            });
            await services.GetRequiredService<IRepository<DoctorApplication>>()
                .InsertAsync(new DoctorApplication { DoctorId = doctorId });
            return true;
        });

        return (user.Id, await TokenAsync(await PortalLoginAsync(phone)));
    }

    private async Task<string> SignInAsync(int tenantId, UserType type)
    {
        var phone = NewPhone();
        await CreateUserAsync(tenantId, type, phone);

        return await TokenAsync(await PortalLoginAsync(phone));
    }

    private static async Task<string> TokenAsync(HttpResponseMessage login)
    {
        return (await ResultAsync(login)).GetProperty("accessToken").GetString();
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method, string url, string token, HttpContent content = null, bool put = false)
    {
        // UpdateProfile is a PUT, by its name.
        using var request = new HttpRequestMessage(put ? HttpMethod.Put : method, url) { Content = content };
        if (token != null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await Api.Client.SendAsync(request);
    }

    private static MultipartFormDataContent FileForm()
    {
        return new MultipartFormDataContent
        {
            { new ByteArrayContent(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0 }), "file", "a.png" }
        };
    }

    private async Task<string> UploadAsync(string token, DocumentType type, string number = null)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(((int)type).ToString()), "type" },
            { new ByteArrayContent(Encoding.ASCII.GetBytes("%PDF-1.7\n%%EOF")), "file", "a.pdf" }
        };
        // Read in the language of the request, Arabic: the day and month must not change places
        var expiryDate = DateTime.UtcNow.AddYears(1).ToString("yyyy") + "-03-04";
        if (number != null)
        {
            form.Add(new StringContent(number), "number");
            form.Add(new StringContent(expiryDate), "expiryDate");
        }

        var document = await ResultAsync(await SendAsync(HttpMethod.Post, "/api/DoctorUpload/Document", token, form));
        document.GetProperty("number").GetString().ShouldBe(number);
        if (number != null)
        {
            document.GetProperty("expiryDate").GetString().ShouldStartWith(expiryDate);
        }

        return document.GetProperty("fileId").GetString();
    }

    private async Task<string> UploadPhotoAsync(string token)
    {
        return (await ResultAsync(await SendAsync(HttpMethod.Post, "/api/DoctorUpload/Photo", token, FileForm())))
            .GetString();
    }

    private async Task<HttpStatusCode> DownloadAsync(string fileId, string token)
    {
        using var response = await SendAsync(HttpMethod.Get, "/api/files/" + fileId, token);

        return response.StatusCode;
    }

    private async Task<string> AuditLogAsync()
    {
        var rows = new List<string>();
        await using var connection = new SqlConnection(Api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("SELECT * FROM AbpAuditLogs", connection);
        await using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            var values = new object[reader.FieldCount];
            reader.GetValues(values);
            rows.Add(string.Join("|", values.OfType<string>()));
        }

        return string.Join("\n", rows);
    }
}

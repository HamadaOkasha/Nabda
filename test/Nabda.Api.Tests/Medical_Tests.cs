using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nabda.Authorization.Roles;
using Nabda.Authorization.Users;
using Nabda.Bookings;
using Nabda.Branches;
using Nabda.Doctors;
using Nabda.EntityFrameworkCore;
using Nabda.Geography;
using Nabda.MultiTenancy;
using Nabda.Patients;
using Nabda.Scheduling;
using Nabda.Services;
using Nabda.Specialties;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Api.Tests;

/// <summary>Who reads and writes medical records, and that each of them is written down.</summary>
[Collection(ApiCollection.Name)]
public class Medical_Tests : ApiTestBase
{
    private const string Root = "/api/services/app/";

    // Friendly refusals
    private const HttpStatusCode Refused = HttpStatusCode.InternalServerError;

    public Medical_Tests(ApiFixture api)
        : base(api)
    {
    }

    private record Clinic(int TenantId, int DoctorId, int PlanId, string Doctor, long PatientId, long AppointmentId);

    [Fact]
    public async Task Only_The_Doctor_Writes_And_Only_Who_Was_Given_It_Reads()
    {
        var clinic = await CreateClinicAsync();
        var other = await CreateClinicAsync();
        var reads = await ReceptionistAsync(clinic, "Clinic.Patients.View", "Clinic.Medical.View");
        var receives = await ReceptionistAsync(clinic, "Clinic.Patients.View", "Clinic.Patients.Edit", "Clinic.Queue");
        var admin = await TokenAsync(await PortalLoginAsync("admin"));
        var secret = "Secret" + Guid.NewGuid().ToString("N");

        await ResultAsync(await SaveRecordAsync(clinic.Doctor, clinic, 0, secret));
        var visit = await ResultAsync(await SaveVisitAsync(clinic.Doctor, clinic, 0, secret));
        var visitId = visit.GetProperty("id").GetInt64();
        var fileId = await UploadAsync(clinic, visitId, secret);

        var paths = new[]
        {
            "MedicalRecord/Get?Id=" + clinic.PatientId, "MedicalRecord/GetVersions?Id=" + clinic.PatientId,
            "MedicalVisit/GetAll?PatientId=" + clinic.PatientId, "MedicalVisit/GetVersions?Id=" + visitId,
            "MedicalVisit/GetForAppointment?Id=" + clinic.AppointmentId, "MedicalAttachment/GetAll?Id=" + clinic.PatientId
        };
        foreach (var path in paths)
        {
            foreach (var token in new[] { clinic.Doctor, reads })
            {
                (await TextAsync(token, path, HttpStatusCode.OK)).ShouldContain(secret, Case.Sensitive, path);
            }

            (await TextAsync(receives, path, HttpStatusCode.Forbidden)).ShouldNotContain(secret);
            (await TextAsync(admin, path, HttpStatusCode.Forbidden)).ShouldNotContain(secret);
            (await TextAsync(null, path, HttpStatusCode.Unauthorized)).ShouldNotContain(secret);
            (await TextAsync(other.Doctor, path, HttpStatusCode.NotFound)).ShouldNotContain(secret);
        }

        (await SendAsync(HttpMethod.Get, "/api/files/" + fileId, clinic.Doctor)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SendAsync(HttpMethod.Get, "/api/files/" + fileId, reads)).StatusCode.ShouldBe(HttpStatusCode.OK);
        foreach (var token in new[] { receives, admin, other.Doctor })
        {
            (await SendAsync(HttpMethod.Get, "/api/files/" + fileId, token)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }

        foreach (var token in new[] { reads, receives })
        {
            (await SaveRecordAsync(token, clinic, 1, "x")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await SaveVisitAsync(token, clinic, 1, "x")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await SendAsync(HttpMethod.Post, "/api/MedicalUpload/Attachment", token, FileForm(clinic.PatientId, null, "x")))
                .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        // A removed file stays, and nobody opens it
        var attachmentId = (await GetAsync(clinic.Doctor, "MedicalAttachment/GetAll?Id=" + clinic.PatientId))
            .GetProperty("items")[0].GetProperty("id").GetInt64();
        await ResultAsync(await PostJsonAsync(clinic.Doctor, "MedicalAttachment/Discard", new { id = attachmentId, reason = "Wrong" }));
        (await SendAsync(HttpMethod.Get, "/api/files/" + fileId, clinic.Doctor)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // The text is in the medical tables and nowhere else
        (await CountAsync("SELECT COUNT(*) FROM AbpAuditLogs WHERE Parameters LIKE '%' + @p + '%' OR Exception LIKE '%' + @p + '%'", secret))
            .ShouldBe(0);
    }

    [Fact]
    public async Task Each_Reading_And_Change_Is_Written_Down_And_Without_It_Nothing_Is_Shown()
    {
        var clinic = await CreateClinicAsync();
        await ResultAsync(await SaveRecordAsync(clinic.Doctor, clinic, 0, "Penicillin"));
        var path = "MedicalRecord/Get?Id=" + clinic.PatientId;
        await GetAsync(clinic.Doctor, path);
        await GetAsync(clinic.Doctor, path);
        (await SaveRecordAsync(clinic.Doctor, clinic, 7, "x")).StatusCode.ShouldBe(Refused);
        (await LogAsync(clinic)).ShouldBe(new[] { "Update", "View", "View" });

        await ExecuteAsync($"ALTER TABLE SensitiveAccessLogs WITH NOCHECK ADD CONSTRAINT CK_Test{clinic.TenantId} CHECK (TenantId IS NULL OR TenantId <> {clinic.TenantId})");
        try
        {
            (await TextAsync(clinic.Doctor, path, HttpStatusCode.InternalServerError)).ShouldNotContain("Penicillin");
            (await SaveRecordAsync(clinic.Doctor, clinic, 1, "Changed")).StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        }
        finally
        {
            await ExecuteAsync($"ALTER TABLE SensitiveAccessLogs DROP CONSTRAINT CK_Test{clinic.TenantId}");
        }

        (await GetAsync(clinic.Doctor, path)).GetProperty("allergies").GetString().ShouldBe("Penicillin");
    }

    [Fact]
    public async Task A_Smaller_Plan_Or_A_Suspended_Clinic_Still_Reads()
    {
        var clinic = await CreateClinicAsync();
        await ResultAsync(await SaveRecordAsync(clinic.Doctor, clinic, 0, "Penicillin"));
        var fileId = await UploadAsync(clinic, null, "X-ray");

        await UpdatePlanAsync(clinic.PlanId, true, false);
        (await SendAsync(HttpMethod.Post, "/api/MedicalUpload/Attachment", clinic.Doctor, FileForm(clinic.PatientId, null, "x")))
            .StatusCode.ShouldBe(Refused);
        await ResultAsync(await SaveRecordAsync(clinic.Doctor, clinic, 1, "Aspirin"));
        await ResultAsync(await SaveVisitAsync(clinic.Doctor, clinic, 0, "Wrong patient"));
        (await UpdatePlanAsync(clinic.PlanId, false, true)).GetProperty("medicalAttachments").GetBoolean()
            .ShouldBeFalse(); // Files belong to a record
        (await SaveRecordAsync(clinic.Doctor, clinic, 2, "x")).StatusCode.ShouldBe(Refused);
        (await SaveVisitAsync(clinic.Doctor, clinic, 1, "x")).StatusCode.ShouldBe(Refused);
        await ShouldReadAsync();
        var visit = await GetAsync(clinic.Doctor, "MedicalVisit/GetForAppointment?Id=" + clinic.AppointmentId);
        visit.GetProperty("canWrite").GetBoolean().ShouldBeFalse();
        await ResultAsync(await PostJsonAsync(clinic.Doctor, "MedicalVisit/Void",
            new { id = visit.GetProperty("visit").GetProperty("id").GetInt64(), versionNumber = 1, reason = "Wrong patient" }));

        await UpdatePlanAsync(clinic.PlanId, true, true);
        await ResultAsync(await SaveRecordAsync(clinic.Doctor, clinic, 2, "Aspirin."));
        (await CanWriteAsync()).ShouldBeTrue();
        await ExecuteAsync($"UPDATE Doctors SET AccountStatus = {(int)AccountStatus.Suspended} WHERE Id = {clinic.DoctorId}");
        (await SaveRecordAsync(clinic.Doctor, clinic, 3, "x")).StatusCode.ShouldBe(Refused);
        (await CanWriteAsync()).ShouldBeFalse();
        await ShouldReadAsync();

        async Task<bool> CanWriteAsync() =>
            (await GetAsync(clinic.Doctor, "MedicalVisit/GetForAppointment?Id=" + clinic.AppointmentId))
                .GetProperty("canWrite").GetBoolean();

        async Task ShouldReadAsync()
        {
            (await GetAsync(clinic.Doctor, "MedicalRecord/Get?Id=" + clinic.PatientId))
                .GetProperty("allergies").GetString().ShouldStartWith("Aspirin");
            (await SendAsync(HttpMethod.Get, "/api/files/" + fileId, clinic.Doctor)).StatusCode.ShouldBe(HttpStatusCode.OK);
        }
    }

    [Fact]
    public async Task The_Reception_Corrects_Details_That_Only_This_Clinic_Sees()
    {
        var clinic = await CreateClinicAsync();
        var reception = await ReceptionistAsync(clinic, "Clinic.Patients.View", "Clinic.Patients.Edit");
        var viewer = await ReceptionistAsync(clinic, "Clinic.Patients.View");
        var patient = await GetAsync(reception, "Patient/Get?Id=" + clinic.PatientId);
        object Change(string birthday, string otherPhone, string name = "Mona Ahmed") => new
        {
            id = clinic.PatientId, fullName = name, dateOfBirth = birthday, gender = 2, address = " Qena ", otherPhone,
            adminNotes = "", rowVersion = patient.GetProperty("rowVersion").GetString()
        };

        (await UpdateAsync(viewer, Change("2000-02-29", null))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await UpdateAsync(reception, Change("2100-01-01", null))).StatusCode.ShouldBe(Refused);
        (await UpdateAsync(reception, Change("1850-01-01", null))).StatusCode.ShouldBe(Refused);
        (await UpdateAsync(reception, Change("2000-02-29", "12"))).StatusCode.ShouldBe(Refused);
        (await UpdateAsync(reception, Change("2000-02-29", "0965331122"))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await UpdateAsync(reception, Change("2000-02-29", null, "Other Name"))).StatusCode.ShouldBe(Refused); // An old screen

        patient = await GetAsync(viewer, "Patient/Get?Id=" + clinic.PatientId);
        patient.GetProperty("fullName").GetString().ShouldBe("Mona Ahmed");
        patient.GetProperty("address").GetString().ShouldBe("Qena");
        patient.GetProperty("otherPhone").GetString().ShouldBe("+20965331122");
        patient.GetProperty("age").GetInt32().ShouldBeGreaterThan(25);
        (await CountAsync("SELECT COUNT(*) FROM Patients p JOIN TenantPatients t ON t.PatientId = p.Id WHERE t.Id = @p AND p.FullName = 'Mona Ali'",
            clinic.PatientId.ToString())).ShouldBe(1);
        (await SendAsync(HttpMethod.Get, Root + "Patient/Get?Id=" + clinic.PatientId, (await CreateClinicAsync()).Doctor))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_Registered_Browser_Takes_Records_Along_And_Brings_Notes_Back()
    {
        var clinic = await CreateClinicAsync();
        var reads = await ReceptionistAsync(clinic, "Clinic.Queue", "Clinic.Medical.View");
        var secret = "Secret" + Guid.NewGuid().ToString("N");
        await ResultAsync(await SaveRecordAsync(clinic.Doctor, clinic, 0, secret));
        await ExecuteAsync($"UPDATE Appointments SET LocalDate = d, SessionDate = d FROM (SELECT CAST(SYSUTCDATETIME() AT TIME ZONE 'UTC' AT TIME ZONE 'Egypt Standard Time' AS date) AS d) t WHERE Id = {clinic.AppointmentId}");
        var doctor = await RegisterBrowserAsync(clinic.Doctor);
        var reception = await RegisterBrowserAsync(reads);

        (await PostJsonAsync(clinic.Doctor, "OfflineSync/DownloadPackage", await ProofAsync(doctor))).StatusCode.ShouldBe(Refused);
        foreach (var device in (await GetAsync(clinic.Doctor, "OfflineDevice/GetAll")).GetProperty("items").EnumerateArray().ToList())
        {
            var approval = new { id = device.GetProperty("id").GetInt64() };
            (await PostJsonAsync(reads, "OfflineDevice/Approve", approval)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            await ResultAsync(await PostJsonAsync(clinic.Doctor, "OfflineDevice/Approve", approval));
        }

        var response = await PostJsonAsync(clinic.Doctor, "OfflineSync/DownloadPackage", await ProofAsync(doctor));
        (await response.Content.ReadAsStringAsync()).ShouldContain(secret);
        response.Headers.CacheControl?.NoStore.ShouldBeTrue();
        (await (await PostJsonAsync(reads, "OfflineSync/DownloadPackage", await ProofAsync(reception))).Content.ReadAsStringAsync())
            .ShouldNotContain(secret);
        (await PostJsonAsync(null, "OfflineSync/DownloadPackage", await ProofAsync(doctor))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await PostJsonAsync(reads, "OfflineSync/DownloadPackage", await ProofAsync(doctor))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var notes = JsonSerializer.Serialize(new
        {
            id = Guid.NewGuid(), sequence = 1, type = 11, executedAt = DateTime.UtcNow, appointmentId = clinic.AppointmentId,
            visit = new { versionNumber = 0, diagnosis = secret, recommendedFollowUpDate = (string)null }
        });
        var proof = await ProofAsync(doctor);
        var results = (await ResultAsync(await PostJsonAsync(clinic.Doctor, "OfflineSync/PushOperations", new
        {
            proof.deviceId, proof.challenge, proof.signature, operations = new[] { notes, notes }
        }))).GetProperty("results").EnumerateArray().ToList();
        results.Select(r => r.GetProperty("result").GetInt32()).ShouldBe(new[] { 1, 1 });
        (await GetAsync(clinic.Doctor, "MedicalVisit/GetForAppointment?Id=" + clinic.AppointmentId))
            .GetProperty("visit").GetProperty("versionNumber").GetInt32().ShouldBe(1);

        // A PIN needs the password, also of someone who is signed in
        async Task<HttpResponseMessage> KeyAsync(string password)
        {
            var signed = await ProofAsync(doctor);
            return await PostJsonAsync(clinic.Doctor, "OfflineDevice/RecoverKey",
                new { signed.deviceId, signed.challenge, signed.signature, password });
        }

        (await KeyAsync("Wrong-" + Password)).StatusCode.ShouldBe(Refused);
        var key = (await ResultAsync(await KeyAsync(Password))).GetProperty("key").GetString();
        Convert.FromBase64String(key).Length.ShouldBe(32);
        (await ResultAsync(await KeyAsync(Password))).GetProperty("key").GetString().ShouldBe(key);
        (await CountAsync("SELECT COUNT(*) FROM AbpAuditLogs WHERE Parameters LIKE '%' + @p + '%' OR Exception LIKE '%' + @p + '%'", secret))
            .ShouldBe(0);

        async Task<(System.Security.Cryptography.ECDsa Key, string Id, long UserId)> RegisterBrowserAsync(string token)
        {
            var pair = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
            var state = await ResultAsync(await PostJsonAsync(token, "OfflineDevice/Register",
                new { name = "Laptop", publicKey = Convert.ToBase64String(pair.ExportSubjectPublicKeyInfo()) }));
            var user = await GetAsync(token, "Session/GetCurrentLoginInformations");
            return (pair, state.GetProperty("deviceId").GetString(), user.GetProperty("user").GetProperty("id").GetInt64());
        }

        async Task<(string deviceId, string challenge, string signature)> SignAsync(
            (System.Security.Cryptography.ECDsa Key, string Id, long UserId) browser)
        {
            var challenge = (await GetAsync(null, "OfflineDevice/GetChallenge")).GetProperty("challenge").GetString();
            var signature = browser.Key.SignData(System.Text.Encoding.UTF8.GetBytes($"{browser.Id}|{browser.UserId}|{challenge}"),
                System.Security.Cryptography.HashAlgorithmName.SHA256);
            return (browser.Id, challenge, Convert.ToBase64String(signature));
        }

        async Task<Signed> ProofAsync((System.Security.Cryptography.ECDsa Key, string Id, long UserId) browser)
        {
            var (deviceId, challenge, signature) = await SignAsync(browser);
            return new Signed(deviceId, challenge, signature);
        }
    }

    private record Signed(string deviceId, string challenge, string signature);

    [Theory]
    [InlineData("2000-02-29", "2026-02-27", 25)]
    [InlineData("2000-02-29", "2026-02-28", 26)]
    [InlineData("2026-01-01", "2026-12-31", 0)]
    [InlineData("2027-01-01", "2026-12-31", null)]
    public void An_Age_Counts_Whole_Years(string birthday, string day, int? expected)
    {
        PatientAge.On(DateOnly.Parse(birthday), DateOnly.Parse(day)).ShouldBe(expected);
    }

    private Task<HttpResponseMessage> SaveRecordAsync(string token, Clinic clinic, int version, string allergies)
    {
        return PostJsonAsync(token, "MedicalRecord/Save", new { patientId = clinic.PatientId, versionNumber = version, allergies });
    }

    private Task<HttpResponseMessage> SaveVisitAsync(string token, Clinic clinic, int version, string diagnosis)
    {
        return PostJsonAsync(token, "MedicalVisit/Save", new
        {
            appointmentId = clinic.AppointmentId, versionNumber = version, diagnosis,
            medicines = new[] { new { name = "Paracetamol", instructions = "1 x 3" } }
        });
    }

    private Task<HttpResponseMessage> UpdateAsync(string token, object body)
    {
        return SendAsync(HttpMethod.Put, Root + "Patient/Update", token, JsonContent.Create(body));
    }

    private Task<HttpResponseMessage> PostJsonAsync(string token, string method, object body)
    {
        return SendAsync(HttpMethod.Post, Root + method, token, JsonContent.Create(body));
    }

    private async Task<JsonElement> GetAsync(string token, string path)
    {
        return await ResultAsync(await SendAsync(HttpMethod.Get, Root + path, token));
    }

    private async Task<string> TextAsync(string token, string path, HttpStatusCode expected)
    {
        var response = await SendAsync(HttpMethod.Get, Root + path, token);
        response.StatusCode.ShouldBe(expected, path);

        return await response.Content.ReadAsStringAsync();
    }

    private static MultipartFormDataContent FileForm(long patientId, long? visitId, string title)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(patientId.ToString()), "patientId" },
            { new StringContent(title), "title" },
            { new ByteArrayContent(Png), "file", "a.png" }
        };
        if (visitId != null)
        {
            form.Add(new StringContent(visitId.ToString()), "visitId");
        }

        return form;
    }

    private async Task<string> UploadAsync(Clinic clinic, long? visitId, string title)
    {
        await ResultAsync(await SendAsync(
            HttpMethod.Post, "/api/MedicalUpload/Attachment", clinic.Doctor, FileForm(clinic.PatientId, visitId, title)));

        return (await GetAsync(clinic.Doctor, "MedicalAttachment/GetAll?Id=" + clinic.PatientId))
            .GetProperty("items")[0].GetProperty("fileId").GetString();
    }

    private async Task<string> ReceptionistAsync(Clinic clinic, params string[] permissions)
    {
        var phone = NewPhone();
        await ResultAsync(await PostJsonAsync(clinic.Doctor, "Staff/Create",
            new { name = "Sara", phoneNumber = phone, password = Password, permissions }));

        return await TokenAsync(await PortalLoginAsync(phone));
    }

    private async Task<JsonElement> UpdatePlanAsync(int id, bool medicalRecords, bool medicalAttachments)
    {
        var name = Guid.NewGuid().ToString("N");

        return await ResultAsync(await SendAsync(HttpMethod.Put, Root + "Plan/Update", await TokenAsync(await PortalLoginAsync("admin")),
            JsonContent.Create(Plan(name, medicalRecords, medicalAttachments, id))));
    }

    private static object Plan(string name, bool medicalRecords, bool medicalAttachments, int id = 0) => new
    {
        id, nameAr = name, nameEn = name, monthlyPrice = 300, maxBranches = 2, maxReceptionists = 5, maxMonthlyMessages = 500,
        medicalRecords, medicalAttachments
    };

    /// <summary>An open clinic with one patient, whose appointment is over.</summary>
    private async Task<Clinic> CreateClinicAsync()
    {
        var plan = await ResultAsync(await PostJsonAsync(await TokenAsync(await PortalLoginAsync("admin")), "Plan/Create",
            Plan(Guid.NewGuid().ToString("N"), true, true)));
        var planId = plan.GetProperty("id").GetInt32();
        var tenant = await CreateTenantAsync();
        var phone = NewPhone();
        var user = await CreateUserAsync(tenant.Id, UserType.Doctor, phone);
        var ids = await InUnitOfWorkAsync(async services =>
        {
            (await services.GetRequiredService<IRepository<Tenant>>().GetAsync(tenant.Id)).EditionId = planId;
            using var asClinic = services.GetRequiredService<IUnitOfWorkManager>().Current.SetTenantId(tenant.Id);
            var context = await services.GetRequiredService<IDbContextProvider<NabdaDbContext>>().GetDbContextAsync();
            (await services.GetRequiredService<RoleManager>().CreateStaticRoles(tenant.Id)).Succeeded.ShouldBeTrue();
            await context.SaveChangesAsync();
            var users = services.GetRequiredService<UserManager>();
            (await users.AddToRoleAsync(await users.GetUserByIdAsync(user.Id), StaticRoleNames.Tenants.Doctor)).Succeeded.ShouldBeTrue();

            async Task<T> AddAsync<T>(T row)
            {
                context.Add(row);
                await context.SaveChangesAsync();
                return row;
            }

            var doctor = await AddAsync(new Doctor
            {
                UserId = user.Id, TenantId = tenant.Id, Slug = tenant.TenancyName, FullName = "Test Doctor", NormalizedName = "test doctor",
                SpecialtyId = await context.Set<Specialty>().Where(s => s.IsActive).Select(s => s.Id).FirstAsync()
            });
            var branch = await AddAsync(new Branch
            {
                TenantId = tenant.Id, OwnerDoctorId = doctor.Id, Name = "Branch", Address = "Street",
                GeoUnitId = await context.Set<GeoUnit>().Where(u => u.Level == GeoLevel.Markaz).Select(u => u.Id).FirstAsync()
            });
            var service = await AddAsync(new Service
            {
                TenantId = tenant.Id, OwnerDoctorId = doctor.Id, NameAr = "كشف", Type = ServiceType.Consultation, Price = 100,
                DurationMinutes = 30
            });
            var session = await AddAsync(new ScheduleSession
            {
                TenantId = tenant.Id, OwnerDoctorId = doctor.Id, BranchId = branch.Id, DayOfWeek = DayOfWeek.Monday,
                StartTime = new TimeOnly(10, 0), EndTime = new TimeOnly(14, 0), SlotMinutes = 15, ValidFrom = new DateOnly(2026, 1, 1)
            });
            var patient = await AddAsync(new Patient { FullName = "Mona Ali", NormalizedName = "mona ali", Phone = "+2" + NewPhone() });
            var tenantPatient = await AddAsync(new TenantPatient
            {
                TenantId = tenant.Id, PatientId = patient.Id, PatientNumber = 1, FullName = "Mona Ali", NormalizedName = "mona ali"
            });
            var start = new DateTime(2026, 6, 1, 8, 0, 0, DateTimeKind.Utc);
            var appointment = await AddAsync(new Appointment
            {
                TenantId = tenant.Id, DoctorId = doctor.Id, BranchId = branch.Id, ServiceId = service.Id, ScheduleSessionId = session.Id,
                TenantPatientId = tenantPatient.Id, Number = Guid.NewGuid().ToString("N")[..Appointment.NumberLength],
                Status = AppointmentStatus.Completed, Source = AppointmentSource.Reception, ServiceName = "كشف", DurationMinutes = 30,
                SessionDate = new DateOnly(2026, 6, 1), LocalDate = new DateOnly(2026, 6, 1), StartTime = new TimeOnly(11, 0),
                EndTime = new TimeOnly(11, 30), StartUtc = start, EndUtc = start.AddMinutes(30), BlockedUntilUtc = start.AddMinutes(30)
            });

            return (Doctor: doctor.Id, Patient: tenantPatient.Id, Appointment: appointment.Id);
        });

        return new Clinic(tenant.Id, ids.Doctor, planId, await TokenAsync(await PortalLoginAsync(phone)), ids.Patient, ids.Appointment);
    }

    private async Task<List<string>> LogAsync(Clinic clinic)
    {
        return await InUnitOfWorkAsync(async services =>
            await (await services.GetRequiredService<IDbContextProvider<NabdaDbContext>>().GetDbContextAsync()).SensitiveAccessLogs
                .Where(l => l.TenantId == clinic.TenantId).OrderBy(l => l.Id).Select(l => l.Action).ToListAsync());
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new SqlConnection(Api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<int> CountAsync(string sql, string value)
    {
        await using var connection = new SqlConnection(Api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@p", value);

        return (int)await command.ExecuteScalarAsync();
    }
}

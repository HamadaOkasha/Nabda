using Abp.Domain.Repositories;
using Abp.Runtime.Session;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nabda.Authorization.Users;
using Nabda.Doctors;
using Nabda.Geography;
using Nabda.MultiTenancy;
using Nabda.Notifications;
using Nabda.Outbox;
using Nabda.PublicPages;
using Nabda.Scheduling;
using Nabda.Timing;
using Shouldly;
using System;
using System.Collections.Generic;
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
        await UploadPhotoAsync(token);
        var geoUnitId = await InUnitOfWorkAsync(services => services.GetRequiredService<IRepository<GeoUnit>>().GetAll()
            .Where(u => u.Level == GeoLevel.Markaz && u.IsActive).Select(u => u.Id).FirstAsync());
        var branchId = Id(await CallAsync(token, "Branch/Create", new
        {
            name = "عيادة قنا", address = "شارع الجميل", geoUnitId, phone = "01055555555", latitude = 26.1551m, longitude = 32.716m
        }));
        await CallAsync(token, "Branch/Publish", new { id = branchId });
        var serviceId = Id(await CallAsync(token, "Service/Create", new { nameAr = "كشف", type = 1, price = 200, durationMinutes = 15 }));
        await CallAsync(token, "Service/SetBranches", new { id = serviceId, branchIds = new[] { branchId } });
        await UploadAsync(token, DocumentType.PracticeLicense, "LIC-" + userId);
        await UploadAsync(token, DocumentType.SyndicateCard, "SYN-" + userId);
        await UploadAsync(token, DocumentType.GraduationCertificate);
        await CallAsync(token, "DoctorApplication/AcceptAgreement", new { version = DataProcessingAgreement.CurrentVersion });
        (await CallAsync(token, "DoctorApplication/RequestPublish", new { })).GetProperty("submitted").GetBoolean().ShouldBeTrue();

        await CallAsync(token, "ScheduleSession/Create", new
        {
            branchId, dayOfWeek = 6, startTime = "17:00", endTime = "21:30", mode = 0, slotMinutes = 15, onlineBookingEnabled = true,
            validFrom = "2026-01-01", breaks = Array.Empty<object>(), serviceIds = Array.Empty<int>()
        });
        var link = await CallAsync(token, "DoctorPage/ChangeSlug", new { slug = " Dr-Test-" + userId });
        var slug = Text(link, "slug");
        slug.ShouldBe("dr-test-" + userId);
        Text(link, "url").ShouldBe("https://nabda.example.test/ar/doctor/" + slug);
        Convert.FromBase64String(Text(link, "qrCode")).Take(4).ShouldBe(Png.Take(4));
        link.GetProperty("isPublic").GetBoolean().ShouldBeFalse();
        var oldSlug = (await DoctorAsync(userId)).Slugs.First(s => s != slug);
        await ShouldHaveNoPageAsync(userId);

        // Licence review
        var applicationId = await ApplicationIdAsync(userId);
        var review = await GetAsync(staff, "DoctorReview/Get?id=" + applicationId);
        await CallAsync(staff, "DoctorReview/AcceptApplication", new { id = applicationId, rowVersion = Text(review, "rowVersion") });

        // The page is there before payment, and says that the doctor cannot be booked
        var page = await ShouldHavePageAsync(userId, "غير مشترك في منصة نبضة", "الاعتماد النهائي لم يكتمل بعد");
        page.ShouldContain("<h1>Test Doctor</h1>");
        page.ShouldContain("كشف");
        page.ShouldContain("200 جنيه");
        page.ShouldContain("السبت");
        page.ShouldContain("من 5:00 م إلى 9:30 م");
        WebUtility.HtmlDecode(page).ShouldContain("href=\"tel:+201055555555\"");
        page.ShouldContain("query=26.155100,32.716000\"");

        // Search engines read the same facts
        var json = page.Split("<script type=\"application/ld+json\">")[1].Split("</script>")[0];
        var data = JsonDocument.Parse(json).RootElement;
        Text(data, "@type").ShouldBe("Physician");
        Text(data, "name").ShouldBe("Test Doctor");
        Text(data, "url").ShouldBe("https://nabda.example.test/ar/doctor/" + slug);
        var location = data.GetProperty("location")[0];
        Text(location, "telephone").ShouldBe("+201055555555");
        Text(location.GetProperty("openingHoursSpecification")[0], "dayOfWeek").ShouldBe("https://schema.org/Saturday");
        Text(location.GetProperty("openingHoursSpecification")[0], "closes").ShouldBe("21:30");
        page.ShouldContain($"src=\"/public/photos/{(await DoctorAsync(userId)).PhotoId}\"");
        page.ShouldContain($"<link rel=\"canonical\" href=\"https://nabda.example.test/ar/doctor/{slug}\" />");
        page.ShouldNotContain((await UserAsync(userId)).PhoneNumber.Substring(3));
        page.ShouldNotContain("LIC-" + userId);
        (await GetAsync(token, "DoctorPage/Get")).GetProperty("isPublic").GetBoolean().ShouldBeTrue();

        // Old links, other spellings and the short address lead to the one page
        foreach (var (address, target) in new[]
                 {
                     ("/ar/doctor/" + oldSlug, "/ar/doctor/" + slug), ("/en/doctor/" + oldSlug, "/en/doctor/" + slug),
                     ("/ar/doctor/" + slug.ToUpperInvariant(), "/ar/doctor/" + slug), ("/doctors/" + slug, "/ar/doctor/" + slug)
                 })
        {
            var redirect = await Api.Client.GetAsync(address);
            redirect.StatusCode.ShouldBe(HttpStatusCode.MovedPermanently, address);
            redirect.Headers.Location.ToString().ShouldBe(target);
        }

        // Payment
        var name = Guid.NewGuid().ToString("N");
        var plan = await CallAsync(staff, "Plan/Create", new { nameAr = name, nameEn = name, monthlyPrice = 300.5m, maxBranches = 2, maxReceptionists = 1, maxMonthlyMessages = 500 });
        plan.GetProperty("maxBranches").GetInt32().ShouldBe(2);
        var planId = Id(plan);
        var clinic = await ClinicAsync(staff, applicationId, stage: 1);
        var activate = new
        {
            applicationId, rowVersion = Text(clinic, "applicationRowVersion"), planId,
            payment = new { months = 1, method = 1, amount = 300.5m, paidOn = DateTime.UtcNow.AddDays(-1).ToString("yyyy-MM-dd") }
        };
        foreach (var other in new[] { token, await StaffWithoutPermissionAsync() })
        {
            (await SendAsync(HttpMethod.Post, Services + "ClinicActivation/Activate", other, JsonContent.Create(activate)))
                .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await SendAsync(HttpMethod.Get, Services + "ClinicActivation/GetAll", other)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await SendAsync(HttpMethod.Get, Services + "Plan/GetAll", other)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        await PayWithReceiptAsync(userId, token, staff, planId);

        // The old session no longer reaches the setup. The same phone and password open the clinic.
        (await SendAsync(HttpMethod.Get, Services + "Branch/GetAll", token)).IsSuccessStatusCode.ShouldBeFalse();
        var login = await ResultAsync(await PortalLoginAsync(phone));
        var clinicToken = login.GetProperty("accessToken").GetString();
        Id((await GetAsync(clinicToken, "Branch/GetAll")).GetProperty("items")[0]).ShouldBe(branchId);
        var subscription = await GetAsync(clinicToken, "Subscription/Get");
        subscription.GetProperty("stage").GetInt32().ShouldBe(2);
        subscription.GetProperty("maxBranches").GetInt32().ShouldBe(2);

        await ShouldHavePageAsync(userId, "وبيانات الطبيب قيد المراجعة", "الاعتماد النهائي لم يكتمل بعد");
        (await GetAsync(clinicToken, "DoctorPage/Get")).GetProperty("slug").GetString().ShouldBe(slug);

        // Final approval opens the bookings
        var availability = $"Availability/Get?branchId={branchId}&serviceId={serviceId}" +
            $"&from={DateTime.UtcNow.AddDays(2):yyyy-MM-dd}&to={DateTime.UtcNow.AddDays(3):yyyy-MM-dd}&channel=1";
        (await GetAsync(clinicToken, availability)).GetProperty("notBookableReason").ValueKind.ShouldBe(JsonValueKind.Number);
        clinic = await ClinicAsync(staff, applicationId, stage: 2);
        await CallAsync(staff, "ClinicActivation/Approve", new { applicationId, rowVersion = Text(clinic, "applicationRowVersion"), title = 1 });
        (await GetAsync(clinicToken, availability)).GetProperty("notBookableReason").ValueKind.ShouldBe(JsonValueKind.Null);
        clinic = await ClinicAsync(staff, applicationId, stage: 3);
        clinic.GetProperty("periodEnd").GetString().ShouldNotBeNull();

        page = await ShouldHavePageAsync(userId, "احجز موعدًا", "<p class=\"lead\">أخصائي ");
        page.ShouldNotContain("الاعتماد النهائي لم يكتمل بعد");

        // From tomorrow: a time of today may be too near to move or cancel
        var tomorrow = EgyptTime.Today(DateTime.UtcNow).AddDays(1);
        (await InUnitOfWorkAsync(services => services.GetRequiredService<IRepository<ScheduleSession>>().GetAll()
            .IgnoreQueryFilters().Where(s => s.BranchId == branchId).ExecuteUpdateAsync(s => s
                .SetProperty(x => x.ValidFrom, tomorrow)))).ShouldBe(1);
        await new GuestVisitor(Api).BookAsync(slug);
        await TakeDepositAsync(clinicToken, serviceId, slug);
        await ShouldHaveDashboardsAsync(clinicToken, staff, name);
        await BeAwayAsync(clinicToken, branchId, serviceId);
        await AskOfPatientsAsync(clinicToken, branchId, slug);

        // A closed clinic has no page
        await SetClinicOpenAsync(userId, false);
        await ShouldHaveNoPageAsync(userId);
        await SetClinicOpenAsync(userId, true);
        await ShouldHavePageAsync(userId);

        // The plan allows one receptionist, also when two are added at once
        var adds = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => SendAsync(HttpMethod.Post, Services + "Staff/Create", clinicToken,
            JsonContent.Create(new { name = "Mona", phoneNumber = NewPhone(), password = Password, permissions = Array.Empty<string>() }))));
        var added = (await ResultAsync(adds.Single(a => a.IsSuccessStatusCode))).GetProperty("id").GetInt64();
        (await SendAsync(HttpMethod.Delete, Services + "Staff/Delete?id=" + added, clinicToken)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // A receptionist signs in, sees only what was given, and is refused at once when disabled
        var receptionPhone = NewPhone();
        var staffId = (await CallAsync(clinicToken, "Staff/Create", new
        {
            name = "Sara", phoneNumber = receptionPhone, password = Password, 
            permissions = new[] { "Clinic.Appointments.Create", "Clinic.Appointments.View", "Clinic.Queue" }
        })).GetProperty("id").GetInt64();
        var reception = await TokenAsync(await PortalLoginAsync(receptionPhone));
        await GetAsync(reception, availability);
        var home = await GetAsync(reception, "Dashboard/GetClinic");
        home.GetProperty("appointments").ValueKind.ShouldBe(JsonValueKind.Object);
        home.GetProperty("figures").ValueKind.ShouldBe(JsonValueKind.Null);
        home.GetProperty("waitingReceipts").ValueKind.ShouldBe(JsonValueKind.Null);
        (await SendAsync(HttpMethod.Get, Services + "Staff/GetAll", reception)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Get, Services + "Subscription/Get", reception)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Get, Services + "DoctorPayment/Get", reception)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        await ReceiveWalkInAsync(clinicToken, reception, branchId, serviceId);
        var cookie = Cookie(await PortalLoginAsync(receptionPhone));
        (await SendAsync(HttpMethod.Post, Services + "Staff/SetPassword", clinicToken,
            JsonContent.Create(new { id = staffId, newPassword = Password }))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await RefreshAsync(cookie)).IsSuccessStatusCode.ShouldBeFalse();
        cookie = Cookie(await PortalLoginAsync(receptionPhone));
        await CallAsync(clinicToken, "Staff/Deactivate", new { id = staffId });
        (await RefreshAsync(cookie)).IsSuccessStatusCode.ShouldBeFalse();
        (await SendAsync(HttpMethod.Get, Services + availability, reception)).IsSuccessStatusCode.ShouldBeFalse();
        (await PortalLoginAsync(receptionPhone)).IsSuccessStatusCode.ShouldBeFalse();

        await ShouldBeToldAsync(clinicToken, staff, userId, applicationId);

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
        await ShouldHaveNoPageAsync(userId);

        // A clinic with payments is never deleted
        var tenantId = (await UserInClinicAsync(userId)).TenantId;
        (await SendAsync(HttpMethod.Delete, Services + "Tenant/Delete?id=" + tenantId, staff)).IsSuccessStatusCode.ShouldBeFalse();
        (await GetAsync(clinicToken, "Subscription/Get")).GetProperty("stage").GetInt32().ShouldBe(3);

        await RejectForGoodAsync(userId, applicationId, phone, clinicToken, staff);
    }

    /// <summary>For good: the doctor still signs in, reads why, and gets the money back once.</summary>
    /// <summary>What happened on the way is in the notices of the clinic and of platform staff.</summary>
    private async Task ShouldBeToldAsync(string doctor, string staff, long userId, int applicationId)
    {
        var doctorId = await InUnitOfWorkAsync(services => services.GetRequiredService<IRepository<DoctorApplication>>()
            .GetAll().Where(a => a.Id == applicationId).Select(a => a.DoctorId).SingleAsync());
        var tenantId = (await UserInClinicAsync(userId)).TenantId;
        var messages = (await InUnitOfWorkAsync(services => services.GetRequiredService<IRepository<OutboxMessage, long>>()
                .GetAll().AsNoTracking().Where(m => m.EventType == StaffNotice.Type).OrderBy(m => m.Id).ToListAsync()))
            .Where(m => m.TenantId == tenantId ||
                        JsonSerializer.Deserialize<StaffNotice.Payload>(m.PayloadJson).DoctorId == doctorId);
        foreach (var message in messages)
        {
            using var session = Api.Services.GetRequiredService<IAbpSession>().Use(message.TenantId, null); // As the outbox does
            await InUnitOfWorkAsync(async services =>
            {
                await services.GetRequiredService<StaffNotice>().HandleAsync(message.Id, message.PayloadJson, default);
                return true;
            });
        }

        var all = (await GetAsync(staff, "Notice/GetAll?maxResultCount=100")).GetProperty("items").EnumerateArray()
            .Where(n => n.GetProperty("targetId").GetInt64() == applicationId).Select(n => Text(n, "kind")).ToList();
        all.ShouldContain(Notices.ApplicationToReview);
        all.ShouldContain(Notices.PaymentToCheck);
        all.ShouldContain(Notices.FinalReviewWaiting);
        all.ShouldNotContain(Notices.DocumentToReview); // They came with the application

        var clinic = await GetAsync(doctor, "Notice/GetAll?maxResultCount=100");
        var kinds = clinic.GetProperty("items").EnumerateArray().Select(n => Text(n, "kind")).ToList();
        kinds.ShouldContain(Notices.NewBooking);
        kinds.ShouldContain(Notices.NewReceipt);
        kinds.ShouldContain(Notices.CancelledByPatient);
        kinds.ShouldNotContain(Notices.ApplicationToReview);
        // Nothing about who the patient is
        clinic.GetRawText().ShouldNotContain("سارة");
        clinic.GetRawText().ShouldNotContain("+201");
    }

    private async Task RejectForGoodAsync(long userId, int applicationId, string phone, string doctor, string staff)
    {
        // As if the final approval had not come yet
        await ScalarTextAsync(
            $"UPDATE Doctors SET FinalApprovedAt = NULL WHERE UserId = {userId}; " +
            "UPDATE Subscriptions SET State = 1, PeriodStart = NULL, PeriodEnd = NULL " +
            $"WHERE TenantId = (SELECT TenantId FROM Doctors WHERE UserId = {userId}); SELECT ''");
        var clinic = await ClinicAsync(staff, applicationId, stage: 2);
        var reject = new { applicationId, rowVersion = Text(clinic, "applicationRowVersion"), reason = "سبب الرفض" };
        (await SendAsync(HttpMethod.Post, Services + "ClinicActivation/Reject", await StaffWithoutPermissionAsync(), JsonContent.Create(reject)))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        await CallAsync(staff, "ClinicActivation/Reject", reject);

        (await PortalLoginAsync(phone)).IsSuccessStatusCode.ShouldBeTrue();
        var subscription = await GetAsync(doctor, "Subscription/Get");
        subscription.GetProperty("stage").GetInt32().ShouldBe(5);
        Text(subscription, "rejectReason").ShouldBe("سبب الرفض");

        clinic = await ClinicAsync(staff, applicationId, stage: 5);
        clinic.GetProperty("refundDue").GetDecimal().ShouldBeGreaterThan(0);
        var refund = new { doctorId = clinic.GetProperty("doctorId").GetInt32(), method = 1, refundedOn = $"{EgyptTime.Today(DateTime.UtcNow):yyyy-MM-dd}" };
        (await SendAsync(HttpMethod.Post, Services + "ClinicActivation/Refund", await StaffWithoutPermissionAsync(), JsonContent.Create(refund)))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        // This doctor has also renewed, so there are two payments
        await CallAsync(staff, "ClinicActivation/Refund", refund);
        (await ClinicAsync(staff, applicationId, stage: 5)).GetProperty("refundDue").GetDecimal().ShouldBeGreaterThan(0);
        await CallAsync(staff, "ClinicActivation/Refund", refund);
        (await ClinicAsync(staff, applicationId, stage: 5)).GetProperty("refundDue").ValueKind.ShouldBe(JsonValueKind.Null);
        (await SendAsync(HttpMethod.Post, Services + "ClinicActivation/Refund", staff, JsonContent.Create(refund)))
            .IsSuccessStatusCode.ShouldBeFalse();
        (await ScalarTextAsync("SELECT STRING_AGG(CAST(Parameters AS nvarchar(max)), '|') FROM AbpAuditLogs"))
            .ShouldNotContain("سبب الرفض");
    }

    private async Task<string> ScalarTextAsync(string sql)
    {
        await using var connection = new SqlConnection(Api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);

        return (string)await command.ExecuteScalarAsync();
    }

    /// <summary>After one booking that the patient cancelled and one that the clinic did.</summary>
    private async Task ShouldHaveDashboardsAsync(string clinic, string staff, string planName)
    {
        var home = await GetAsync(clinic, "Dashboard/GetClinic");
        var day = home.GetProperty("appointments");
        foreach (var count in new[] { "today", "confirmedToday", "waitingNow", "pending", "nextDays", "withoutDoctor" })
        {
            day.GetProperty(count).GetInt32().ShouldBe(0, count);
        }

        home.GetProperty("waitingReceipts").GetInt32().ShouldBe(0);
        home.GetProperty("figures").GetProperty("patients").GetInt32().ShouldBe(2);
        home.GetProperty("figures").GetProperty("newPatientsThisMonth").GetInt32().ShouldBe(2);
        home.GetProperty("figures").GetProperty("followUpsThisMonth").GetInt32().ShouldBe(0);
        home.GetProperty("figures").GetProperty("valueThisMonth").GetDecimal().ShouldBe(0);
        (await GetAsync(clinic, "Appointment/GetWithoutDoctor")).GetProperty("items").GetArrayLength().ShouldBe(0);

        // Nabda sees its own business. Other tests add to it.
        var platform = await GetAsync(staff, "PlatformDashboard/Get");
        platform.GetProperty("plans").EnumerateArray().Single(p => Text(p, "nameEn") == planName)
            .GetProperty("count").GetInt32().ShouldBe(1);
        platform.GetProperty("activeSubscriptions").GetInt32().ShouldBeGreaterThan(0);
        platform.GetProperty("monthlyRevenue").GetDecimal().ShouldBeGreaterThanOrEqualTo(300.5m);
        platform.GetProperty("newDoctorsThisMonth").GetInt32().ShouldBeGreaterThan(0);

        foreach (var (token, path) in new[]
                 {
                     (clinic, "PlatformDashboard/Get"), (await StaffWithoutPermissionAsync(), "PlatformDashboard/Get"),
                     (staff, "Dashboard/GetClinic"), (await StaffWithoutPermissionAsync(), "Dashboard/GetClinic")
                 })
        {
            (await SendAsync(HttpMethod.Get, Services + path, token)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }
    }

    /// <summary>A procedure shows the visitor what it asks, and only the clinic books it.</summary>
    private async Task AskOfPatientsAsync(string clinic, int branchId, string slug)
    {
        var requirements = new { minAge = 18, maxAge = 40, gender = 2, genderReason = "سبب طبي", referralRequired = true, preparation = "صيام 6 ساعات" };
        var made = await CallAsync(clinic, "Service/Create", new { nameAr = "منظار", type = 3, price = 900, durationMinutes = 15, requirements });
        made.GetProperty("requirements").GetProperty("maxAge").GetInt32().ShouldBe(40);
        await CallAsync(clinic, "Service/SetBranches", new { id = Id(made), branchIds = new[] { branchId } });

        await new GuestVisitor(Api).ShouldNotBookProcedureAsync(slug, branchId, Id(made));
        await CallAsync(clinic, "Service/Deactivate", new { id = Id(made) });
    }

    /// <summary>A leave over a booked day: the clinic tells the patient, and cancels.</summary>
    private async Task BeAwayAsync(string clinic, int branchId, int serviceId)
    {
        // One of these days is the clinic's
        var slot = (await GetAsync(clinic, $"Availability/Get?branchId={branchId}&serviceId={serviceId}" +
                $"&from={DateTime.UtcNow.AddDays(2):yyyy-MM-dd}&to={DateTime.UtcNow.AddDays(8):yyyy-MM-dd}&channel=1"))
            .GetProperty("slots").EnumerateArray()
            .First(s => s.GetProperty("reason").ValueKind == JsonValueKind.Null);
        var id = (await CallAsync(clinic, "Appointment/Create", new
        {
            key = Guid.NewGuid(), branchId, serviceId, scheduleSessionId = slot.GetProperty("scheduleSessionId").GetInt32(),
            sessionDate = Text(slot, "sessionDate"), startUtc = Text(slot, "startUtc"), fullName = "نور علي",
            phoneNumber = NewPhone(), consentVersion = Text(await GetAsync(clinic, "Appointment/GetConsent"), "version"), language = "ar"
        })).GetProperty("id").GetInt64();
        async Task<JsonElement> ListedAsync() => (await GetAsync(clinic, "Appointment/GetWithoutDoctor")).GetProperty("items");
        (await ListedAsync()).GetArrayLength().ShouldBe(0);

        var date = Text(slot, "sessionDate");
        object Leave(int confirmedAppointmentCount) => new { type = 0, fromDate = date, toDate = date, confirmedAppointmentCount };
        (await CallAsync(clinic, "ScheduleException/Create", Leave(0))).GetProperty("saved").GetBoolean().ShouldBeFalse();
        (await CallAsync(clinic, "ScheduleException/Create", Leave(1))).GetProperty("saved").GetBoolean().ShouldBeTrue();
        (await GetAsync(clinic, "Dashboard/GetClinic")).GetProperty("appointments").GetProperty("withoutDoctor").GetInt32().ShouldBe(1);

        async Task<string> ContactedAsync(bool isContacted)
        {
            await CallAsync(clinic, "Appointment/SetContacted", new { id, isContacted });
            var item = (await ListedAsync()).EnumerateArray().ShouldHaveSingleItem();
            item.GetProperty("id").GetInt64().ShouldBe(id);
            return item.GetProperty("contactedAt").GetString();
        }

        var first = await ContactedAsync(true);
        first.ShouldNotBeNull();
        (await ContactedAsync(true)).ShouldBe(first); // Keeps who was first
        (await ContactedAsync(false)).ShouldBeNull();

        // Told about this leave. It is deleted, and a new one comes
        await ContactedAsync(true);
        var leaveId = (await GetAsync(clinic, "ScheduleException/GetAll")).GetProperty("items")[0].GetProperty("id").GetInt32();
        await SendAsync(HttpMethod.Delete, Services + "ScheduleException/Delete?id=" + leaveId, clinic);
        (await ListedAsync()).GetArrayLength().ShouldBe(0);
        (await SendAsync(HttpMethod.Post, Services + "Appointment/SetContacted", clinic, JsonContent.Create(new { id, isContacted = false })))
            .IsSuccessStatusCode.ShouldBeTrue();
        (await SendAsync(HttpMethod.Post, Services + "Appointment/SetContacted", clinic, JsonContent.Create(new { id, isContacted = true })))
            .IsSuccessStatusCode.ShouldBeFalse();
        await CallAsync(clinic, "ScheduleException/Create", Leave(1));
        (await ListedAsync())[0].GetProperty("contactedAt").ValueKind.ShouldBe(JsonValueKind.Null);

        await CallAsync(clinic, "Appointment/Cancel", new { id, isForPatient = false, reason = "Away" });
        (await ListedAsync()).GetArrayLength().ShouldBe(0);

        // The day is open again: on a Saturday the follow-up is booked on it
        leaveId = (await GetAsync(clinic, "ScheduleException/GetAll")).GetProperty("items")[0].GetProperty("id").GetInt32();
        (await SendAsync(HttpMethod.Delete, Services + "ScheduleException/Delete?id=" + leaveId, clinic)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var log = await ScalarTextAsync("SELECT STRING_AGG(CAST(Parameters AS nvarchar(max)), '|') FROM AbpAuditLogs");
        log.ShouldContain("scheduleSessionId");
        log.ShouldNotContain("نور علي");
        log.ShouldNotContain("hasReferral");
    }

    /// <summary>The doctor sends a receipt twice, because the first one is rejected.</summary>
    private async Task PayWithReceiptAsync(long userId, string doctor, string staff, int planId)
    {
        (await SendAsync(HttpMethod.Put, Services + "Plan/UpdatePaymentInstructions", staff,
            JsonContent.Create(new { textAr = "حوّل إلى nabda@instapay", textEn = "Pay nabda@instapay" }))).StatusCode.ShouldBe(HttpStatusCode.OK);
        var options = await GetAsync(doctor, "DoctorPayment/Get");
        options.GetProperty("canSend").GetBoolean().ShouldBeTrue();
        Text(options.GetProperty("instructions"), "textEn").ShouldBe("Pay nabda@instapay");
        options.GetProperty("plans").EnumerateArray().Select(Id).ShouldContain(planId);
        options.GetProperty("lastRequest").ValueKind.ShouldBe(JsonValueKind.Null);

        for (var isConfirmed = false; ; isConfirmed = true)
        {
            (await SendReceiptAsync(doctor, planId, "IP " + userId)).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await SendReceiptAsync(doctor, planId, "OTHER" + userId)).IsSuccessStatusCode.ShouldBeFalse();
            options = await GetAsync(doctor, "DoctorPayment/Get");
            options.GetProperty("canSend").GetBoolean().ShouldBeFalse();
            var file = "/api/files/" + Text(options.GetProperty("lastRequest"), "receiptFileId");

            var others = new[] { (await CreateDoctorAsync()).Token, await StaffWithoutPermissionAsync() };
            foreach (var other in others)
            {
                (await SendAsync(HttpMethod.Get, file, other)).IsSuccessStatusCode.ShouldBeFalse();
            }

            foreach (var other in others.Append(doctor))
            {
                (await SendAsync(HttpMethod.Get, Services + "PaymentRequest/GetAll", other)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            }

            foreach (var allowed in new[] { doctor, staff })
            {
                (await (await SendAsync(HttpMethod.Get, file, allowed)).Content.ReadAsByteArrayAsync()).ShouldBe(Png);
            }

            var request = (await GetAsync(staff, "PaymentRequest/GetAll?maxResultCount=100")).GetProperty("items").EnumerateArray()
                .Single(r => file.EndsWith(Text(r, "receiptFileId")));
            request.GetProperty("isFirst").GetBoolean().ShouldBeTrue();
            request.GetProperty("amount").GetDecimal().ShouldBe(300.5m);
            request.GetProperty("expectedAmount").GetDecimal().ShouldBe(300.5m);
            var id = request.GetProperty("id").GetInt64();
            var rowVersion = Text(request, "rowVersion");
            if (isConfirmed)
            {
                await CallAsync(staff, "PaymentRequest/Confirm", new
                {
                    id, rowVersion,
                    payment = new { months = 1, method = 2, amount = 300.5m, referenceNumber = Text(request, "referenceNumber"), paidOn = Text(request, "paidOn") }
                });
                return;
            }

            await CallAsync(staff, "PaymentRequest/Reject", new { id, rowVersion, reason = "لم يصل المبلغ" });
            options = await GetAsync(doctor, "DoctorPayment/Get");
            options.GetProperty("canSend").GetBoolean().ShouldBeTrue();
            Text(options.GetProperty("lastRequest"), "rejectReason").ShouldBe("لم يصل المبلغ");
        }
    }

    /// <summary>A patient pays a deposit, the clinic cancels, and the money goes back.</summary>
    private async Task TakeDepositAsync(string clinic, int serviceId, string slug)
    {
        async Task SetPolicyAsync(int paymentPolicy, decimal? depositAmount)
        {
            (await SendAsync(HttpMethod.Put, Services + "Service/Update", clinic, JsonContent.Create(new
            {
                id = serviceId, nameAr = "كشف", type = 1, price = 200, durationMinutes = 15, paymentPolicy, depositAmount,
                bookingEnabled = true
            }))).StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        await SetPolicyAsync(1, 50);
        (await SendAsync(HttpMethod.Post, Services + "PaymentAccount/Create", clinic,
            JsonContent.Create(new { method = 3, accountNumber = "x", accountName = "x" }))).IsSuccessStatusCode.ShouldBeFalse();
        await CallAsync(clinic, "PaymentAccount/Create", new { method = 2, accountNumber = "clinic@instapay", accountName = "Clinic" });
        var account = (await GetAsync(clinic, "PaymentAccount/GetAll")).GetProperty("items").EnumerateArray().Single().GetProperty("id").GetInt32();
        object Limit(decimal monthlyLimit) => new
        {
            id = account, method = 2, accountNumber = "clinic@instapay", accountName = "Clinic", isActive = true, monthlyLimit
        };
        foreach (var limit in new[] { 0, -1, 10_000_001, 50.005m })
        {
            (await SendAsync(HttpMethod.Put, Services + "PaymentAccount/Update", clinic, JsonContent.Create(Limit(limit))))
                .IsSuccessStatusCode.ShouldBeFalse();
        }

        (await SendAsync(HttpMethod.Put, Services + "PaymentAccount/Update", clinic, JsonContent.Create(Limit(50))))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        foreach (var other in new[] { (await CreateDoctorAsync()).Token, await StaffWithoutPermissionAsync(), null })
        {
            (await SendAsync(HttpMethod.Post, Services + "PaymentAccount/SetActive", other, JsonContent.Create(new { id = account })))
                .IsSuccessStatusCode.ShouldBeFalse();
            (await SendAsync(HttpMethod.Get, Services + "AppointmentPayment/GetAccounts", other)).IsSuccessStatusCode.ShouldBeFalse();
        }

        // While it is paused, patients do not transfer
        await CallAsync(clinic, "PaymentAccount/SetActive", new { id = account, isActive = false });
        (await Api.Client.GetStringAsync("/en/doctor/" + slug)).ShouldNotContain("EGP 50");
        (await SendAsync(HttpMethod.Put, Services + "PaymentAccount/Update", clinic, JsonContent.Create(Limit(50))))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        (await GetAsync(clinic, "PaymentAccount/GetAll")).GetProperty("items")[0].GetProperty("isActive").GetBoolean().ShouldBeFalse();
        await CallAsync(clinic, "PaymentAccount/SetActive", new { id = account, isActive = true });

        var visitor = new GuestVisitor(Api);
        await visitor.PayDepositAsync(slug, "ref 1");
        var payment = await WaitingPaymentAsync();
        payment.GetProperty("amount").GetDecimal().ShouldBe(50);
        Text(payment, "referenceNumber").ShouldBe("REF1");
        Text(payment, "patientName").ShouldBe("Huda Ali");

        // The receipt is for this clinic only
        var file = "/api/files/" + Text(payment, "receiptFileId");
        (await (await SendAsync(HttpMethod.Get, file, clinic)).Content.ReadAsByteArrayAsync()).ShouldBe(Png);
        foreach (var other in new[] { (await CreateDoctorAsync()).Token, await StaffWithoutPermissionAsync(), null })
        {
            (await SendAsync(HttpMethod.Get, file, other)).IsSuccessStatusCode.ShouldBeFalse();
            (await SendAsync(HttpMethod.Get, Services + "AppointmentPayment/GetAll", other)).IsSuccessStatusCode.ShouldBeFalse();
        }

        await CallAsync(clinic, "AppointmentPayment/Reject", new { id = payment.GetProperty("id").GetInt64(), reason = "No money yet" });
        await visitor.PayAgainAsync("No money yet", "ref 1");
        payment = await WaitingPaymentAsync();
        var id = payment.GetProperty("id").GetInt64();
        await CallAsync(clinic, "AppointmentPayment/Accept", new { id, amount = 50, referenceNumber = "ref 1" });
        await visitor.ShouldSeeAsync("<dt>Paid</dt><dd>EGP 50");
        var full = (await GetAsync(clinic, "PaymentAccount/GetAll")).GetProperty("items").EnumerateArray().Single();
        full.GetProperty("usedThisMonth").GetDecimal().ShouldBe(50);
        full.GetProperty("isLimitReached").GetBoolean().ShouldBeTrue();
        (await GetAsync(clinic, "AppointmentPayment/GetAccounts")).GetProperty("items").GetArrayLength().ShouldBe(1);
        await CallAsync(clinic, "Appointment/Confirm", new { id = payment.GetProperty("appointmentId").GetInt64() });
        await CallAsync(clinic, "AppointmentPayment/AddCharge", new
        {
            key = Guid.NewGuid(), appointmentId = payment.GetProperty("appointmentId").GetInt64(),
            description = "Private words", amount = 35
        });
        await visitor.ShouldSeeAsync("<dt>Extra charges</dt><dd>EGP 35");

        var appointmentId = payment.GetProperty("appointmentId").GetInt64();
        await CallAsync(clinic, "Appointment/Cancel", new { id = appointmentId, isForPatient = false, reason = "Ill" });
        await visitor.ShouldSeeAsync("The clinic has to return what you paid");
        (await GetAsync(clinic, "AppointmentPayment/GetAll?filter=2")).GetProperty("totalCount").GetInt32().ShouldBe(1);
        await CallAsync(clinic, "AppointmentPayment/Refund", new
        {
            id, key = Guid.NewGuid(), method = 2, amount = 50, referenceNumber = "back 1", reason = "Cancelled"
        });
        await visitor.ShouldSeeAsync("<dt>Returned to you</dt><dd>EGP 50");
        (await GetAsync(clinic, "AppointmentPayment/GetAll?filter=2")).GetProperty("totalCount").GetInt32().ShouldBe(0);
        var money = await GetAsync(clinic, "AppointmentPayment/GetOfAppointment?id=" + appointmentId);
        var charge = money.GetProperty("charges").EnumerateArray().Single();
        Text(charge, "description").ShouldBe("Private words");
        money.GetProperty("totalPrice").GetDecimal().ShouldBe(money.GetProperty("price").GetDecimal() + 35);
        money.GetProperty("canAddCharge").GetBoolean().ShouldBeFalse();
        await CallAsync(clinic, "AppointmentPayment/VoidCharge", new { id = charge.GetProperty("id").GetInt64(), reason = "Mistake" });
        money.GetProperty("held").GetDecimal().ShouldBe(0);
        money.GetProperty("payments").GetArrayLength().ShouldBe(2);
        money.GetProperty("refunds").GetArrayLength().ShouldBe(1);

        await SetPolicyAsync(0, null);

        async Task<JsonElement> WaitingPaymentAsync()
        {
            return (await GetAsync(clinic, "AppointmentPayment/GetAll")).GetProperty("items").EnumerateArray().Single();
        }
    }

    private Task<HttpResponseMessage> SendReceiptAsync(string token, int planId, string reference)
    {
        return SendAsync(HttpMethod.Post, "/api/DoctorUpload/PaymentReceipt", token, new MultipartFormDataContent
        {
            { new StringContent(planId.ToString()), "planId" }, { new StringContent("1"), "months" }, { new StringContent("2"), "method" },
            { new StringContent(reference), "referenceNumber" }, { new StringContent("300.5"), "amount" },
            { new StringContent(EgyptTime.Today(DateTime.UtcNow).ToString("yyyy-MM-dd")), "paidOn" },
            { new ByteArrayContent(Png), "file", "receipt.png" }
        });
    }

    /// <summary>A patient without an appointment, from the door to the end of the visit.</summary>
    private async Task ReceiveWalkInAsync(string doctor, string reception, int branchId, int serviceId)
    {
        var today = EgyptTime.Today(DateTime.UtcNow);
        var date = today.ToString("yyyy-MM-dd");
        // Always open now
        (await InUnitOfWorkAsync(services => services.GetRequiredService<IRepository<ScheduleSession>>().GetAll()
            .IgnoreQueryFilters().Where(s => s.BranchId == branchId).ExecuteUpdateAsync(s => s
                .SetProperty(x => x.DayOfWeek, today.DayOfWeek).SetProperty(x => x.ValidFrom, today)
                .SetProperty(x => x.StartTime, new TimeOnly(0, 0)).SetProperty(x => x.EndTime, new TimeOnly(23, 59)))))
            .ShouldBe(1);
        var queue = await GetAsync(reception, "Queue/Get");
        var sessionId = queue.GetProperty("sessions")[0].GetProperty("scheduleSessionId").GetInt32();

        var consent = await GetAsync(reception, "Appointment/GetConsent");
        Text(consent, "text").ShouldContain("نص مؤقت");
        var phone = NewPhone();
        object Booking(string version) => new
        {
            key = Guid.NewGuid(), branchId, serviceId, scheduleSessionId = sessionId, sessionDate = date, isWalkIn = true,
            fullName = "هدى علي", phoneNumber = phone, consentVersion = version, language = "ar"
        };
        foreach (var version in new[] { null, "old" })
        {
            (await SendAsync(HttpMethod.Post, Services + "Appointment/Create", reception, JsonContent.Create(Booking(version))))
                .IsSuccessStatusCode.ShouldBeFalse();
        }

        var appointment = await CallAsync(reception, "Appointment/Create", Booking(Text(consent, "version")));
        appointment.GetProperty("patientPhone").ValueKind.ShouldBe(JsonValueKind.Null);
        var id = appointment.GetProperty("id").GetInt64();

        // Only what was given
        (await SendAsync(HttpMethod.Get, Services + "Patient/GetAll", reception)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        foreach (var (method, body) in new (string, object)[]
                 {
                     ("Cancel", new { id, reason = "x" }), ("Confirm", new { id }),
                     ("Reschedule", new { id, key = Guid.NewGuid(), branchId, scheduleSessionId = sessionId, sessionDate = date })
                 })
        {
            (await SendAsync(HttpMethod.Post, Services + "Appointment/" + method, reception, JsonContent.Create(body)))
                .StatusCode.ShouldBe(HttpStatusCode.Forbidden, method);
        }

        var entryId = (await CallAsync(reception, "Queue/CheckIn", new { id })).GetProperty("id").GetInt64();
        await ShouldShowDayAsync(confirmed: 1, waiting: 1, completed: 0);
        await CallAsync(reception, "Queue/MarkUrgent", new { id = entryId, reason = "ضيق تنفس" });
        (await CallAsync(reception, "Queue/CallNext", new { scheduleSessionId = sessionId, date }))
            .GetProperty("entryId").GetInt64().ShouldBe(entryId);
        await SendDoneAsync("Queue/Start");
        queue = await GetAsync(doctor, "Queue/Get?date=" + date);
        queue.GetProperty("openConsultation").GetProperty("id").GetInt64().ShouldBe(entryId);
        var patient = queue.GetProperty("sessions")[0].GetProperty("patients")[0];
        Text(patient, "patientName").ShouldBe("هدى علي");
        patient.GetProperty("isUrgent").GetBoolean().ShouldBeTrue();
        await SetFollowUpsAsync(doctor, reception, serviceId, branchId);
        await SendDoneAsync("Queue/Finish");
        await ShouldShowDayAsync(confirmed: 0, waiting: 0, completed: 1);

        // The doctor finds them by phone, the reception does not
        var list = $"Appointment/GetAll?from={date}&to={date}&keyword=";
        (await GetAsync(reception, list + phone)).GetProperty("totalCount").GetInt32().ShouldBe(0);
        (await GetAsync(reception, list + Uri.EscapeDataString("هدي"))).GetProperty("totalCount").GetInt32().ShouldBe(1);
        var found = (await GetAsync(doctor, list + phone)).GetProperty("items")[0];
        found.GetProperty("status").GetInt32().ShouldBe(3);
        Text(found, "patientPhone").ShouldEndWith(phone);
        (await GetAsync(doctor, "Appointment/Get?id=" + id)).GetProperty("history").GetArrayLength().ShouldBe(2);
        (await GetAsync(doctor, "Patient/GetAll?keyword=" + phone)).GetProperty("totalCount").GetInt32().ShouldBe(1);
        var month = $"Report/GetMonth?year={today.Year}&month={today.Month}";
        (await SendAsync(HttpMethod.Get, Services + month, reception)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var report = await GetAsync(doctor, month);
        report.GetProperty("walkIn").GetInt32().ShouldBe(1);
        report.GetProperty("completed").GetInt32().ShouldBe(1);
        report.GetProperty("completedOnline").GetInt32().ShouldBe(0);
        report.GetProperty("completedValue").GetDecimal().ShouldBe(200);
        report.GetProperty("messageAllowance").GetInt32().ShouldBe(500);
        (await SendAsync(HttpMethod.Get, Services + "Appointment/GetAll?from=2026-01-01&to=2027-01-01", doctor))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await FollowUpAsync(doctor, reception, found, sessionId, phone);

        async Task ShouldShowDayAsync(int confirmed, int waiting, int completed)
        {
            var day = (await GetAsync(reception, "Dashboard/GetClinic")).GetProperty("appointments");
            day.GetProperty("confirmedToday").GetInt32().ShouldBe(confirmed);
            day.GetProperty("waitingNow").GetInt32().ShouldBe(waiting);
            day.GetProperty("completedToday").GetInt32().ShouldBe(completed);
        }

        async Task SendDoneAsync(string method)
        {
            (await SendAsync(HttpMethod.Post, Services + method, reception, JsonContent.Create(new { id = entryId })))
                .StatusCode.ShouldBe(HttpStatusCode.OK, method);
        }
    }

    /// <summary>Two of them, for 20 pounds each.</summary>
    private async Task SetFollowUpsAsync(string doctor, string reception, int serviceId, int branchId)
    {
        object Policy(int maxCount) => new
        {
            id = serviceId, isEnabled = true, maxCount, validityDays = 14, price = 20, durationMinutes = 10, paymentPolicy = 0,
            onlineBookingEnabled = true, branchIds = new[] { branchId }
        };
        async Task<HttpStatusCode> SaveAsync(string token, int maxCount) => (await SendAsync(
            HttpMethod.Put, Services + "FollowUp/UpdatePolicy", token, JsonContent.Create(Policy(maxCount)))).StatusCode;

        (await SaveAsync(reception, 2)).ShouldBe(HttpStatusCode.Forbidden);
        (await SaveAsync(doctor, 0)).ShouldBe(HttpStatusCode.BadRequest);
        (await GetAsync(doctor, "FollowUp/GetPolicy?id=" + serviceId)).GetProperty("isEnabled").GetBoolean().ShouldBeFalse();
        (await SaveAsync(doctor, 2)).ShouldBe(HttpStatusCode.OK);
        (await SaveAsync(doctor, 2)).ShouldBe(HttpStatusCode.OK); // Again, over its own rows
        var policy = await GetAsync(doctor, "FollowUp/GetPolicy?id=" + serviceId);
        policy.GetProperty("price").GetDecimal().ShouldBe(20);
        policy.GetProperty("branchIds").GetArrayLength().ShouldBe(1);
    }

    /// <summary>One is booked by the reception for someone who is here, the other by the patient.</summary>
    private async Task FollowUpAsync(string doctor, string reception, JsonElement visit, int sessionId, string phone)
    {
        var id = visit.GetProperty("id").GetInt64();
        var branchId = visit.GetProperty("branchId").GetInt32();
        var given = await GetAsync(reception, "FollowUp/GetForAppointment?id=" + id);
        given.GetProperty("remaining").GetInt32().ShouldBe(2);
        given.GetProperty("canBook").GetBoolean().ShouldBeTrue();
        var today = EgyptTime.Today(DateTime.UtcNow);
        var next = today.AddDays(7).ToString("yyyy-MM-dd");
        var times = $"Availability/Get?branchId={branchId}&serviceId={visit.GetProperty("serviceId").GetInt32()}&channel=1" +
            $"&from={next}&to={today.AddDays(21):yyyy-MM-dd}&originalAppointmentId={id}";
        var free = (await GetAsync(reception, times)).GetProperty("slots").EnumerateArray()
            .Where(s => !s.TryGetProperty("reason", out var reason) || reason.ValueKind == JsonValueKind.Null)
            .Select(s => Text(s, "date")).ToList();
        free.ShouldContain(next);
        free.Max().CompareTo(today.AddDays(14).ToString("yyyy-MM-dd")).ShouldBeLessThanOrEqualTo(0);

        var booking = new
        {
            key = Guid.NewGuid(), originalAppointmentId = id, branchId, scheduleSessionId = sessionId,
            sessionDate = today.ToString("yyyy-MM-dd"), isWalkIn = true
        };
        (await SendAsync(HttpMethod.Post, Services + "FollowUp/Book", await StaffWithoutPermissionAsync(), JsonContent.Create(booking)))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var booked = await CallAsync(reception, "FollowUp/Book", booking);
        (await CallAsync(reception, "FollowUp/Book", booking)).GetProperty("id").GetInt64()
            .ShouldBe(booked.GetProperty("id").GetInt64());
        var followUp = await GetAsync(doctor, "Appointment/Get?id=" + booked.GetProperty("id").GetInt64());
        followUp.GetProperty("type").GetInt32().ShouldBe(2);
        followUp.GetProperty("originalAppointmentId").GetInt64().ShouldBe(id);
        Text(followUp, "patientName").ShouldBe("هدى علي");
        followUp.GetProperty("price").GetDecimal().ShouldBe(20);

        var month = $"Report/GetMonth?year={today.Year}&month={today.Month}";
        var report = await GetAsync(doctor, month);
        (report.GetProperty("followUps").GetInt32(), report.GetProperty("completedFollowUps").GetInt32()).ShouldBe((1, 0));
        var entryId = (await CallAsync(reception, "Queue/CheckIn", new { id = booked.GetProperty("id").GetInt64() }))
            .GetProperty("id").GetInt64();
        foreach (var step in new[] { "Start", "Finish" })
        {
            (await SendAsync(HttpMethod.Post, Services + "Queue/" + step, reception, JsonContent.Create(new { id = entryId })))
                .StatusCode.ShouldBe(HttpStatusCode.OK, step);
        }

        report = await GetAsync(doctor, month);
        (report.GetProperty("followUps").GetInt32(), report.GetProperty("completedFollowUps").GetInt32()).ShouldBe((1, 1));
        (await GetAsync(doctor, "Dashboard/GetClinic")).GetProperty("figures").GetProperty("followUpsThisMonth").GetInt32()
            .ShouldBe(1);

        var visitor = new GuestVisitor(Api, phone);
        await visitor.FollowUpAsync(Text(visit, "number"));
        given = await GetAsync(reception, "FollowUp/GetForAppointment?id=" + id);
        given.GetProperty("remaining").GetInt32().ShouldBe(0);
        given.GetProperty("canBook").GetBoolean().ShouldBeFalse();
        given.GetProperty("items").GetArrayLength().ShouldBe(2);

        // Where it is now is no place to move it to
        var online = given.GetProperty("items").EnumerateArray()
            .Single(i => i.GetProperty("id").GetInt64() != booked.GetProperty("id").GetInt64());
        var places = (await GetAsync(reception, times.Replace("originalAppointmentId=" + id,
                "movedAppointmentId=" + online.GetProperty("id").GetInt64()))).GetProperty("slots").EnumerateArray()
            .Select(s => Text(s, "date") + Text(s, "startTime")).ToList();
        places.ShouldNotBeEmpty();
        places.ShouldNotContain(Text(online, "date") + Text(online, "startTime"));
        await BeAwayAsync(doctor, reception, online.GetProperty("id").GetInt64(), visitor);
    }

    /// <summary>The doctor is away twice: first the patient takes another time, then none.</summary>
    private async Task BeAwayAsync(string doctor, string reception, long appointmentId, GuestVisitor visitor)
    {
        var first = await RecordAsync();
        await visitor.ChooseAfterAbsenceAsync();
        var row = await RowAsync(first);
        row.GetProperty("outcome").GetInt32().ShouldBe(1);
        row.GetProperty("offers").GetArrayLength().ShouldBeGreaterThan(0);
        Text(row.GetProperty("new"), "date").ShouldNotBe(Text(row.GetProperty("old"), "date"));

        var second = await RecordAsync();
        await visitor.DeclineAfterAbsenceAsync();
        (await RowAsync(second)).GetProperty("outcome").GetInt32().ShouldBe(2);
        (await GetAsync(doctor, "EmergencyAbsence/GetAll")).GetProperty("totalCount").GetInt32().ShouldBe(2);
        await CallAsync(doctor, "EmergencyAbsence/End", new { id = second });
        await CallAsync(doctor, "EmergencyAbsence/End", new { id = second }); // Twice
        (await SendAsync(HttpMethod.Post, Services + "EmergencyAbsence/End", doctor,
            JsonContent.Create(new { id = second, toDate = "2099-01-01" }))).IsSuccessStatusCode.ShouldBeFalse();

        var get = Services + "EmergencyAbsence/Get?id=" + first;
        (await SendAsync(HttpMethod.Get, get, await StaffWithoutPermissionAsync())).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Get, get, null)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await SendAsync(HttpMethod.Get, get, (await CreateDoctorAsync()).Token)).IsSuccessStatusCode.ShouldBeFalse();

        // The reception works with its own list, which does not tell the reason
        (await SendAsync(HttpMethod.Get, get, reception)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // The whole day of the appointment. The first answer only counts, and the last request is sent twice
        async Task<int> RecordAsync()
        {
            var date = Text(await GetAsync(doctor, "Appointment/Get?id=" + appointmentId), "date");
            object Absence(int count, string reason = "Ill") => new
            {
                reason, fromDate = date, toDate = date, confirmedAppointmentCount = count
            };
            (await SendAsync(HttpMethod.Post, Services + "EmergencyAbsence/Create", await StaffWithoutPermissionAsync(),
                JsonContent.Create(Absence(0)))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await SendAsync(HttpMethod.Post, Services + "EmergencyAbsence/Create", doctor, JsonContent.Create(Absence(0, null))))
                .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            var asked = await CallAsync(doctor, "EmergencyAbsence/Create", Absence(0));
            asked.GetProperty("id").ValueKind.ShouldBe(JsonValueKind.Null);
            var count = asked.GetProperty("appointmentCount").GetInt32();
            count.ShouldBeGreaterThan(0);

            return (await CallAsync(doctor, "EmergencyAbsence/Create", Absence(count))).GetProperty("id").GetInt32();
        }

        async Task<JsonElement> RowAsync(int id)
        {
            return (await GetAsync(doctor, "EmergencyAbsence/Get?id=" + id)).GetProperty("appointments").EnumerateArray()
                .Single(a => a.GetProperty("appointmentId").GetInt64() == appointmentId);
        }
    }

    /// <summary>The page, its photo and the sitemap must always agree.</summary>
    private async Task<string> ShouldHavePageAsync(long userId, params string[] texts)
    {
        var (slug, _, photoId) = await DoctorAsync(userId);

        var response = await Api.Client.GetAsync("/ar/doctor/" + slug);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var html = await response.Content.ReadAsStringAsync();
        texts.ShouldAllBe(text => html.Contains(text));

        var photo = await Api.Client.GetAsync("/public/photos/" + photoId);
        photo.StatusCode.ShouldBe(HttpStatusCode.OK);
        photo.Content.Headers.ContentType.ToString().ShouldBe("image/png");
        (await photo.Content.ReadAsByteArrayAsync()).ShouldBe(Png);

        var sitemap = await Api.Client.GetStringAsync("/sitemap.xml");
        sitemap.ShouldContain($"<loc>https://nabda.example.test/ar/doctor/{slug}</loc>");
        sitemap.ShouldContain($"<loc>https://nabda.example.test/en/doctor/{slug}</loc>");

        return html;
    }

    private async Task ShouldHaveNoPageAsync(long userId)
    {
        var (slug, slugs, photoId) = await DoctorAsync(userId);

        // An old link must not tell that there is a hidden page either
        foreach (var path in slugs.Select(s => "/ar/doctor/" + s).Append("/public/photos/" + photoId))
        {
            (await Api.Client.GetAsync(path)).StatusCode.ShouldBe(HttpStatusCode.NotFound, path);
        }

        (await Api.Client.GetStringAsync("/sitemap.xml")).ShouldNotContain(slug);
    }

    private Task<(string Slug, List<string> Slugs, Guid PhotoId)> DoctorAsync(long userId)
    {
        return InUnitOfWorkAsync(async services =>
        {
            var doctor = await services.GetRequiredService<IRepository<Doctor>>().SingleAsync(d => d.UserId == userId);
            var slugs = await services.GetRequiredService<IRepository<DoctorSlug>>().GetAll()
                .Where(s => s.DoctorId == doctor.Id).Select(s => s.Slug).ToListAsync();
            return (doctor.Slug, slugs, doctor.ProfileImageId.Value);
        });
    }

    private async Task SetClinicOpenAsync(long userId, bool isOpen)
    {
        var tenantId = (await UserInClinicAsync(userId)).TenantId;
        (await InUnitOfWorkAsync(services => services.GetRequiredService<IRepository<Tenant>>().GetAll()
            .Where(t => t.Id == tenantId).ExecuteUpdateAsync(s => s.SetProperty(t => t.IsActive, isOpen)))).ShouldBe(1);
    }

    private async Task UploadPhotoAsync(string token)
    {
        await ResultAsync(await SendAsync(HttpMethod.Post, "/api/DoctorUpload/Photo", token,
            new MultipartFormDataContent { { new ByteArrayContent(Png), "file", "a.png" } }));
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

using Shouldly;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace Nabda.Tests.Architecture;

/// <summary>
/// Calls that get around data isolation, or around Clock, are made only where this file says why.
/// </summary>
public class SourceCode_Tests
{
    private const string Seeding = "Seeding runs without a session and names the tenant in its conditions";

    private static readonly (string Call, string Pattern)[] IsolationBypasses =
    {
        ("DisableFilter", @"\bDisableFilter\b"),
        ("IgnoreQueryFilters", @"\bIgnoreQueryFilters\b"),
        ("raw SQL", @"\b(FromSql\w*|ExecuteSql\w*|SqlQuery\w*|SqlCommand|GetDbConnection|CreateCommand)\b"),
        ("ExecuteUpdate", @"\bExecuteUpdate(Async)?\b"),
        ("ExecuteDelete", @"\bExecuteDelete(Async)?\b"),
        ("BatchUpdate", @"\bBatchUpdate(Async)?\b"),
        ("BatchDelete", @"\bBatchDelete(Async)?\b"),
        ("SetTenantId", @"\bSetTenantId\b"),
        ("AbpSession.Use", @"(?i)session\w*\s*[?!]?\.\s*Use\s*\("),
        ("EnableFilter AssignOwnerToClinic", @"\bEnableFilter\s*\([^;]*?\bAssignOwnerToClinic\b"),
        ("FilterOverrides", @"\bFilterOverrides\b"),
        ("OverrideFilter", @"\bOverrideFilter\b")
    };

    private static readonly (string Call, string Pattern)[] SystemTime =
    {
        ("system time", @"\bDateTime(Offset)?\s*\.\s*(Now|UtcNow|Today)\b")
    };

    private static readonly (string File, string Call, string Reason)[] AllowedBypasses =
    {
        ("Nabda.Core/Doctors/DoctorRegistrationManager.cs", "DisableFilter", "A doctor's account, also a deleted one or one in a clinic, must block registering its phone again; only that it exists is told"),
        ("Nabda.Core/Authorization/Login/PasswordLoginManager.cs", "DisableFilter", "A login finds the accounts of a phone number in every clinic, before anyone is signed in"),
        ("Nabda.Core/Authorization/Login/PasswordResetManager.cs", "DisableFilter", "A reset finds the accounts of a proven phone number in every clinic, before anyone is signed in"),
        ("Nabda.Core/Authorization/Login/LoginTicketManager.cs", "ExecuteUpdate", "A login ticket, platform data, is consumed in one statement so that it works only once"),
        ("Nabda.EntityFrameworkCore/EntityFrameworkCore/Repositories/OutboxMessageRepository.cs", "raw SQL", "Claiming outbox messages, platform data, needs lock hints"),
        ("Nabda.EntityFrameworkCore/EntityFrameworkCore/Repositories/OutboxMessageRepository.cs", "ExecuteUpdate", "An outbox message, platform data, is saved only while its claim still holds"),
        ("Nabda.EntityFrameworkCore/EntityFrameworkCore/Repositories/OtpCodeRepository.cs", "ExecuteUpdate", "One-time codes, platform data, are counted, verified and consumed in one statement each, against races"),
        ("Nabda.Core/Data/OldRecordsCleaner.cs", "ExecuteDelete", "Deletes expired requests, tickets and sessions, platform data that nothing can use any more"),
        ("Nabda.Core/Data/OldRecordsCleaner.cs", "DisableFilter", "Deletes the old audit logs of every clinic, for the worker only"),
        ("Nabda.Application/Auditing/AuditLogAppService.cs", "DisableFilter", "Shows what deleted employees did; only the soft delete filter is off"),
        ("Nabda.EntityFrameworkCore/Locking/SqlServerAppLock.cs", "raw SQL", "Calls sp_getapplock, which reads no table"),
        ("Nabda.Core/Branches/BranchGeoUnitUsage.cs", "DisableFilter", "Platform staff delete geography; returns only whether any branch uses it"),
        ("Nabda.Core/Branches/PublishedBranchCheck.cs", "DisableFilter", "A review by platform staff asks whether a doctor has a published branch; returns only yes or no"),
        ("Nabda.EntityFrameworkCore/EntityFrameworkCore/Seed/SeedHelper.cs", "IgnoreQueryFilters", Seeding),
        ("Nabda.EntityFrameworkCore/EntityFrameworkCore/Seed/Host/DefaultEditionCreator.cs", "IgnoreQueryFilters", Seeding),
        ("Nabda.EntityFrameworkCore/EntityFrameworkCore/Seed/Host/DefaultLanguagesCreator.cs", "IgnoreQueryFilters", Seeding),
        ("Nabda.EntityFrameworkCore/EntityFrameworkCore/Seed/Host/DefaultSettingsCreator.cs", "IgnoreQueryFilters", Seeding),
        ("Nabda.EntityFrameworkCore/EntityFrameworkCore/Seed/Host/HostRoleAndUserCreator.cs", "IgnoreQueryFilters", Seeding),
        ("Nabda.EntityFrameworkCore/EntityFrameworkCore/Seed/Tenants/DefaultTenantBuilder.cs", "IgnoreQueryFilters", Seeding),
        ("Nabda.EntityFrameworkCore/EntityFrameworkCore/Seed/Tenants/TenantRoleAndUserBuilder.cs", "IgnoreQueryFilters", Seeding),
        ("Nabda.EntityFrameworkCore/EntityFrameworkCore/Seed/Tenants/TenantRolesBuilder.cs", "IgnoreQueryFilters", Seeding),
        ("Nabda.EntityFrameworkCore/EntityFrameworkCore/Seed/Geography/GeographyImporter.cs", "IgnoreQueryFilters", "Seeding of platform data, which must also see deleted units so as not to add them again"),
        ("Nabda.EntityFrameworkCore/EntityFrameworkCore/Seed/Host/DefaultSpecialtiesCreator.cs", "IgnoreQueryFilters", "Seeding of platform data, which must also see deleted specialties so as not to add them again"),
        ("Nabda.Application/MultiTenancy/TenantAppService.cs", "SetTenantId", "Creating a tenant makes its roles and admin user inside that tenant"),
        ("Nabda.Core/Authorization/Login/LoginAccountChecker.cs", "SetTenantId", "Reads the signing-in user in the tenant of their own token"),
        ("Nabda.Core/Authorization/Login/LoginClaimsFactory.cs", "SetTenantId", "Makes the claims of the account that has just signed in, in its own tenant"),
        ("Nabda.Core/Authorization/Login/PasswordLoginManager.cs", "SetTenantId", "Checks and counts the password of each account found, in its own tenant"),
        ("Nabda.Core/Doctors/DoctorApplicationManager.cs", "SetTenantId", "Doctor applications, platform data, are used outside any tenant, also by a doctor who has one"),
        ("Nabda.Core/Doctors/DoctorDocumentFileAccessPolicy.cs", "SetTenantId", "Reads the document and its doctor, platform data, outside any tenant"),
        ("Nabda.Core/Doctors/DoctorIdLookup.cs", "SetTenantId", "Finds the doctor, platform data, of an account that may be in a tenant"),
        ("Nabda.Core/Doctors/DoctorProfileImageFileAccessPolicy.cs", "SetTenantId", "Reads the doctor of a photo, platform data, outside any tenant"),
        ("Nabda.Core/PublicPages/PublicDoctorFinder.cs", "DisableFilter", "Finds the doctors with a published branch in every clinic; of a branch it returns only the place"),
        ("Nabda.Core/PublicPages/PublicDoctorFinder.cs", "SetTenantId", "Asks whether the doctor of a public page can be booked, as their clinic"),
        ("Nabda.Core/Bookings/PhoneBookings.cs", "DisableFilter", "The limits of a phone number are for all clinics together; returns only counts, and the clinic of an appointment whose number and phone the patient knows"),
        ("Nabda.Core/Patients/PatientAccountBookings.cs", "DisableFilter", "A patient sees their own appointments in every clinic; every query starts from the patients of their account"),
        ("Nabda.Core/Patients/PatientAccountManager.cs", "DisableFilter", "A deleted account keeps its phone; only the soft delete filter is off"),
        ("Nabda.Core/Bookings/AppointmentReminders.cs", "DisableFilter", "Finds the appointments of tomorrow in every clinic, for the worker only"),
        ("Nabda.Core/Bookings/AppointmentReminders.cs", "AbpSession.Use", "Reminds as the clinic of each appointment"),
        ("Nabda.Core/FollowUps/FollowUpReminders.cs", "DisableFilter", "Finds the follow-ups that nobody has booked in every clinic, for the worker only"),
        ("Nabda.Core/FollowUps/FollowUpReminders.cs", "AbpSession.Use", "Reminds as the clinic of each visit"),
        ("Nabda.Core/Offline/DeviceManager.cs", "DisableFilter", "A revoked browser asks, before anyone is signed in, whether to delete its data; returns only yes or no"),
        ("Nabda.Core/Offline/DeviceManager.cs", "SetTenantId", "Notes that a revoked browser has deleted its data, in the clinic it was registered in"),
        ("Nabda.Core/Notifications/UserNotices.cs", "SetTenantId", "Reads and writes the notices of one user in their own tenant"),
        ("Nabda.Core/Notifications/UserNotices.cs", "ExecuteUpdate", "Marks the notices of one user as read; the statement names the user"),
        ("Nabda.Core/Notifications/StaffNotice.cs", "SetTenantId", "Reads the application and the platform staff that a notice is for, outside any tenant"),
        ("Nabda.Application/PublicPages/GuestBookingAppService.cs", "AbpSession.Use", "A visitor books as the clinic of the doctor whose page was found"),
        ("Nabda.Application/PublicPages/GuestAppointmentAppService.cs", "AbpSession.Use", "A visitor acts on their own appointment in its clinic, found by its number and their phone"),
        ("Nabda.Application/PublicPages/GuestAppointmentAppService.cs", "DisableFilter", "Shows a deleted branch or session of the patient's own appointment; only the soft delete filter is off"),
        ("Nabda.Application/Absences/EmergencyAbsenceAppService.cs", "DisableFilter", "Names the deleted branches and sessions of an absence; only the soft delete filter is off"),
        ("Nabda.Application/PublicPages/PublicDirectoryAppService.cs", "SetTenantId", "Reads the places of the published branches of a doctor whom PublicDoctorFinder returned"),
        ("Nabda.Application/PublicPages/PublicDirectoryAppService.cs", "DisableFilter", "Visitors are no doctor; the query names the doctor"),
        ("Nabda.Application/PublicPages/PublicDoctorAppService.cs", "SetTenantId", "Reads what a clinic has published, for the doctor whose page was found"),
        ("Nabda.Application/PublicPages/PublicDoctorAppService.cs", "DisableFilter", "Visitors are no doctor; every query names the doctor whose page was found"),
        ("Nabda.Core/Subscriptions/ClinicActivationManager.cs", "SetTenantId", "Sets up the clinic it has just created, and applies the limits of a clinic's new plan"),
        ("Nabda.Core/Subscriptions/PlatformReceiptFileAccessPolicy.cs", "SetTenantId", "Reads the receipt and its doctor, platform data, outside any tenant"),
        ("Nabda.EntityFrameworkCore/EntityFrameworkCore/OwnedRowsMover.cs", "EnableFilter AssignOwnerToClinic", "The one place that moves a doctor's rows to their new clinic"),
        ("Nabda.EntityFrameworkCore/EntityFrameworkCore/OwnedRowsMover.cs", "IgnoreQueryFilters", "Also moves deleted rows; always with the doctor's ID and only rows without a clinic"),
        ("Nabda.Core/Doctors/DoctorNotification.cs", "SetTenantId", "Reads the phone number of one doctor, whose account belongs to the clinic after payment"),
        ("Nabda.Core/Doctors/DoctorRegistrationManager.cs", "SetTenantId", "Applicants and their profiles belong to no tenant"),
        ("Nabda.Core/Authorization/Login/PasswordResetManager.cs", "SetTenantId", "Changes the password of each account of a proven phone number, in its own tenant"),
        ("Nabda.Core/Authorization/Login/PasswordChangedNotification.cs", "SetTenantId", "Reads the one account whose password was changed, in its own tenant"),
        ("Nabda.Application/Users/UserAppService.cs", "SetTenantId", "Platform staff unlock an account of a clinic, which needs Pages.Users"),
        ("Nabda.Core/Authorization/Users/UserManager.cs", "SetTenantId", "Reads whether an account is active in its own tenant"),
        ("Nabda.Core/Notifications/NotificationManager.cs", "SetTenantId", "Notification templates and logs, platform data, are used outside any tenant"),
        ("Nabda.Core/Otp/OtpManager.cs", "SetTenantId", "One-time codes, platform data, are used outside any tenant"),
        ("Nabda.Core/Outbox/OutboxProcessor.cs", "AbpSession.Use", "A message is handled as the tenant that wrote it"),
        ("Nabda.Core/Bookings/BookingTransaction.cs", "SetTenantId", "A booking opens its own transactions and gives them the clinic of the caller, never another one")
    };

    // Comments are dropped, strings are kept as they are
    private static readonly Regex CommentOrString = new(
        "\"\"\"[\\s\\S]*?\"\"\"|@\"(?:\"\"|[^\"])*\"|\"(?:\\\\.|[^\"\\\\\\n])*\"|'(?:\\\\.|[^'\\\\\\n])+'|(?<comment>//[^\\n]*|/\\*[\\s\\S]*?\\*/)");

    [Fact]
    public void Data_Isolation_Should_Be_Bypassed_Only_Where_Allowed()
    {
        Problems(NabdaCode.SourceFiles(), IsolationBypasses, AllowedBypasses).ShouldBeEmpty();
    }

    [Fact]
    public void Time_Should_Come_From_Clock()
    {
        Problems(NabdaCode.SourceFiles(), SystemTime).ShouldBeEmpty();
    }

    [Fact]
    public void Should_Report_Calls_That_Are_Not_Allowed_And_Entries_That_Are_Not_Needed()
    {
        var files = new[]
        {
            ("Bad.cs", "query.IgnoreQueryFilters(); uow.DisableFilter(\"x\"); db.Database.ExecuteSqlRaw(\"\");"),
            ("Worse.cs", "var url = \"http://x\"; q.ExecuteDeleteAsync(); q.ExecuteUpdate(s); db.Set<A>().FromSqlRaw(\"\");"),
            ("Batch.cs", "r.BatchDeleteAsync(x => true); r.BatchUpdate(x => x, x => true);"),
            ("Tenant.cs", "uow.SetTenantId(2); AbpSession.Use(2, null); _abpSession?.Use(null, 1); app.Use(next);"),
            ("Filters.cs", "uow.EnableFilter(\"a\", NabdaDataFilters.AssignOwnerToClinic); o.FilterOverrides.Add(f); o.OverrideFilter(\"a\", false);"),
            ("Comment.cs", "// IgnoreQueryFilters\n/* ExecuteDelete */ var x = 1;")
        };

        Problems(files, IsolationBypasses, ("Bad.cs", "DisableFilter", "reason"), ("Gone.cs", "raw SQL", "reason"))
            .ShouldBe(new[]
            {
                "Bad.cs: IgnoreQueryFilters",
                "Bad.cs: raw SQL",
                "Worse.cs: raw SQL",
                "Worse.cs: ExecuteUpdate",
                "Worse.cs: ExecuteDelete",
                "Batch.cs: BatchUpdate",
                "Batch.cs: BatchDelete",
                "Tenant.cs: SetTenantId",
                "Tenant.cs: AbpSession.Use",
                "Filters.cs: EnableFilter AssignOwnerToClinic",
                "Filters.cs: FilterOverrides",
                "Filters.cs: OverrideFilter",
                "Gone.cs: raw SQL is allowed but not used"
            });
    }

    [Theory]
    [InlineData("var now = DateTime.Now;")]
    [InlineData("var now = DateTime.UtcNow;")]
    [InlineData("var today = System.DateTime.Today;")]
    [InlineData("var seconds = DateTimeOffset.Now.ToUnixTimeSeconds();")]
    public void Should_Report_System_Time(string code)
    {
        Problems(new[] { ("Bad.cs", code) }, SystemTime).ShouldBe(new[] { "Bad.cs: system time" });
    }

    private static List<string> Problems(
        IEnumerable<(string File, string Text)> files,
        (string Call, string Pattern)[] calls,
        params (string File, string Call, string Reason)[] allowed)
    {
        var used = files
            .SelectMany(f =>
            {
                var code = CommentOrString.Replace(f.Text, m => m.Groups["comment"].Success ? " " : m.Value);
                return calls.Where(c => Regex.IsMatch(code, c.Pattern)).Select(c => (f.File, c.Call));
            })
            .ToList();

        return used
            .Where(u => !allowed.Any(a => a.File == u.File && a.Call == u.Call))
            .Select(u => $"{u.File}: {u.Call}")
            .Concat(allowed
                .Where(a => !used.Contains((a.File, a.Call)))
                .Select(a => $"{a.File}: {a.Call} is allowed but not used"))
            .ToList();
    }
}

using Nabda.Authorization.Roles;
using System.Net.Http.Headers;
using Abp.Auditing;
using Abp.Authorization;
using Abp.Authorization.Users;
using Abp.Domain.Repositories;
using Abp.Runtime.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nabda.Authorization.Login;
using Nabda.Authorization.Users;
using Shouldly;
using System.Net.Http.Json;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Api.Tests;

[Collection(ApiCollection.Name)]
public class Login_Tests : ApiTestBase
{
    public Login_Tests(ApiFixture api)
        : base(api)
    {
    }

    [Fact]
    public async Task Login_Should_Return_A_Short_Session_And_A_Protected_Cookie()
    {
        var tenant = await CreateTenantAsync();
        var other = await CreateTenantAsync();
        var phone = NewPhone();
        var user = await CreateUserAsync(tenant.Id, UserType.Receptionist, phone);

        // A tenant in the header and the query string changes nothing
        using var response = await PortalLoginAsync(phone, tenantHeader: other.Id);
        var session = await ResultAsync(response);

        session.GetProperty("userId").GetInt64().ShouldBe(user.Id);
        session.GetProperty("userType").GetString().ShouldBe("Receptionist");
        session.GetProperty("expireInSeconds").GetInt32().ShouldBe(900);
        session.GetProperty("requiresClinicChoice").GetBoolean().ShouldBeFalse();

        var token = Read(session);
        Claim(token, AbpClaimTypes.TenantId).ShouldBe(tenant.Id.ToString());
        Claim(token, "nabda_user_type").ShouldBe("Receptionist");
        token.Claims.ShouldNotContain(c => c.Type == "AspNet.Identity.SecurityStamp");
        (token.ValidTo - token.ValidFrom).ShouldBe(TimeSpan.FromMinutes(15));

        var cookie = SetCookie(response);
        cookie.ShouldStartWith(PortalCookie + "=");
        var attributes = cookie.ToLowerInvariant().Split("; ").Skip(1).ToList();
        attributes.ShouldContain("httponly");
        attributes.ShouldContain("secure");
        attributes.ShouldContain("samesite=strict");
        attributes.ShouldContain("path=/api/tokenauth");
        attributes.ShouldNotContain(a => a.StartsWith("expires") || a.StartsWith("domain"));
        session.GetRawText().ShouldNotContain(cookie.Split(';')[0].Split('=')[1]);

        using var remembered = await PortalLoginAsync(phone, rememberMe: true);
        SetCookie(remembered).ToLowerInvariant().ShouldContain("expires=");
    }

    [Fact]
    public async Task Every_Failed_Login_Should_Look_The_Same()
    {
        var tenant = await CreateTenantAsync();
        var closed = await CreateTenantAsync(isActive: false);
        string active = NewPhone(), inactive = NewPhone(), inClosedClinic = NewPhone(), patient = NewPhone();
        await CreateUserAsync(tenant.Id, UserType.Doctor, active);
        await CreateUserAsync(tenant.Id, UserType.Doctor, inactive, isActive: false);
        await CreateUserAsync(closed.Id, UserType.Doctor, inClosedClinic);
        await CreateUserAsync(null, UserType.Patient, patient, userName: PasswordLoginManager.GetPatientUserName("+2" + patient));

        var failures = new List<(HttpStatusCode, string)>
        {
            await FailAsync("PortalLogin", new { login = NewPhone(), password = Password }),
            await FailAsync("PortalLogin", new { login = active, password = "Wrong-passw0rd" }),
            await FailAsync("PortalLogin", new { login = inactive, password = Password }),
            await FailAsync("PortalLogin", new { login = inClosedClinic, password = Password }),
            // A patient's account is not a portal account, and a doctor's is not a patient account
            await FailAsync("PortalLogin", new { login = patient, password = Password }),
            await FailAsync("PortalLogin", new { login = PasswordLoginManager.GetPatientUserName("+2" + patient), password = Password }),
            await FailAsync("PatientLogin", new { phone = active, password = Password }),
            await FailAsync("PatientLogin", new { phone = "not a phone", password = Password }),
            await FailAsync("SelectClinic", new { ticket = "0000", accountId = 1 })
        };

        failures.Distinct().Count().ShouldBe(1);
        // Arabic is the default language
        JsonDocument.Parse(failures[0].Item2).RootElement.GetProperty("error").GetProperty("message").GetString()
            .ShouldContain("الحساب مقفل مؤقتاً");
    }

    [Fact]
    public async Task Parallel_Wrong_Passwords_Should_Lock_The_Account()
    {
        var tenant = await CreateTenantAsync();
        var phone = NewPhone();
        var user = await CreateUserAsync(tenant.Id, UserType.Doctor, phone);
        var expected = await FailAsync("PortalLogin", new { login = NewPhone(), password = Password });
        var spellings = new[] { phone, "+2" + phone, "0 " + phone.Substring(1) };

        // In rounds: an attempt that waits too long for the lock is refused without being counted
        for (var round = 0; round < 20 && !(await LoginAttemptsAsync())
                 .Any(a => a.UserId == user.Id && a.Result == AbpLoginResultType.LockedOut); round++)
        {
            var attempts = await Task.WhenAll(Enumerable.Range(0, 5).Select(i =>
                FailAsync("PortalLogin", new { login = spellings[i % spellings.Length], password = "Wrong-passw0rd" })));

            attempts.Distinct().ShouldBe(new[] { expected });
        }

        // Every counted guess is recorded: the limit was reached after five, not after many more
        (await LoginAttemptsAsync())
            .Count(a => a.UserId == user.Id && a.Result == AbpLoginResultType.InvalidPassword)
            .ShouldBe(5);
        (await FailAsync("PortalLogin", new { login = phone, password = Password })).ShouldBe(expected);
    }

    [Fact]
    public async Task Wrong_Admin_Passwords_In_A_Reset_Should_Lock_The_Account()
    {
        var admin = await CreateUserAsync(null, UserType.PlatformStaff);
        await InUnitOfWorkAsync(async services =>
        {
            var userManager = services.GetRequiredService<UserManager>();
            await userManager.AddToRoleAsync(await userManager.GetUserByIdAsync(admin.Id), StaticRoleNames.Host.Admin);
            return true;
        });
        var token = (await ResultAsync(await PortalLoginAsync(admin.UserName))).GetProperty("accessToken").GetString();

        for (var guess = 0; guess < 5; guess++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/services/app/User/ResetPassword")
            {
                Content = JsonContent.Create(new { adminPassword = "Wrong-passw0rd" + guess, userId = admin.Id, newPassword = Password })
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            (await Api.Client.SendAsync(request)).IsSuccessStatusCode.ShouldBeFalse();
        }

        (await PortalLoginAsync(admin.UserName)).IsSuccessStatusCode.ShouldBeFalse();
    }

    [Fact]
    public async Task Every_Spelling_Of_A_Name_Should_Wait_For_The_Lock_Of_The_Account()
    {
        var staff = await CreateUserAsync(null, UserType.PlatformStaff);
        // The database takes the full-width letter for the plain one
        var spellings = new[] { staff.UserName, staff.EmailAddress, "\uFF55" + staff.UserName.Substring(1) };
        var expected = await FailAsync("PortalLogin", new { login = NewPhone(), password = Password });

        await using (var connection = new SqlConnection(Api.ConnectionString))
        {
            await connection.OpenAsync();
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
            await using var command = new SqlCommand(
                "EXEC sp_getapplock @Resource = @name, @LockMode = 'Exclusive', @LockOwner = 'Transaction'",
                connection, transaction);
            command.Parameters.AddWithValue("@name", "Login:user:" + staff.Id);
            await command.ExecuteNonQueryAsync();

            // Even the right password is not checked while another attempt on the account is
            foreach (var login in spellings)
            {
                (await FailAsync("PortalLogin", new { login, password = Password })).ShouldBe(expected);
            }
        }

        foreach (var login in spellings)
        {
            using var response = await PortalLoginAsync(login);
            (await ResultAsync(response)).GetProperty("userId").GetInt64().ShouldBe(staff.Id);
        }
    }

    [Fact]
    public async Task Staff_Should_Sign_In_By_User_Name_Or_Email_And_Patients_By_Phone()
    {
        var staff = await CreateUserAsync(null, UserType.PlatformStaff);
        var phone = NewPhone();
        var patient = await CreateUserAsync(
            null, UserType.Patient, phone, userName: PasswordLoginManager.GetPatientUserName("+2" + phone));

        foreach (var login in new[] { staff.UserName, staff.EmailAddress.ToUpperInvariant() })
        {
            using var response = await PortalLoginAsync(login);
            var session = await ResultAsync(response);
            session.GetProperty("userId").GetInt64().ShouldBe(staff.Id);
            Claim(Read(session), AbpClaimTypes.TenantId).ShouldBeNull();
        }

        using var patientResponse = await PostAsync("PatientLogin", new { phone, password = Password });
        (await ResultAsync(patientResponse)).GetProperty("userId").GetInt64().ShouldBe(patient.Id);
        SetCookie(patientResponse).ShouldStartWith("nabda_rt_patient=");
        SetCookie(patientResponse).ToLowerInvariant().ShouldContain("expires=");

        // Each site refreshes only its own session
        var patientToken = Cookie(patientResponse).Split('=')[1];
        using var wrongSite = await RefreshAsync(PortalCookie + "=" + patientToken);
        wrongSite.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var refreshed = await RefreshAsync(Cookie(patientResponse), "patient");
        (await ResultAsync(refreshed)).GetProperty("userType").GetString().ShouldBe("Patient");
    }

    [Theory]
    [InlineData(UserType.Doctor, true, true)]
    [InlineData(UserType.Applicant, false, true)]
    [InlineData(UserType.Receptionist, true, false)]
    [InlineData(UserType.PlatformStaff, false, false)]
    public async Task Only_Doctors_And_Applicants_Should_Carry_A_Doctor_Id(UserType type, bool inClinic, bool expected)
    {
        int? tenantId = inClinic ? (await CreateTenantAsync()).Id : null;
        var phone = NewPhone();
        var user = await CreateUserAsync(tenantId, type, phone);

        using var response = await PortalLoginAsync(type == UserType.PlatformStaff ? user.UserName : phone);
        using var refreshed = await RefreshAsync(Cookie(response));

        foreach (var session in new[] { await ResultAsync(response), await ResultAsync(refreshed) })
        {
            Claim(Read(session), "nabda_doctor_id").ShouldBe(expected ? user.Id.ToString() : null);
        }
    }

    [Fact]
    public async Task Person_With_Several_Accounts_Should_Choose_After_The_Password()
    {
        var first = await CreateTenantAsync();
        var second = await CreateTenantAsync();
        var phone = NewPhone();
        var doctor = await CreateUserAsync(first.Id, UserType.Doctor, phone);
        var receptionist = await CreateUserAsync(second.Id, UserType.Receptionist, phone);
        var applicant = await CreateUserAsync(null, UserType.Applicant, phone);
        var stranger = await CreateUserAsync(first.Id, UserType.Doctor, NewPhone());

        using var response = await PortalLoginAsync(phone);
        var choice = await ResultAsync(response);

        choice.GetProperty("requiresClinicChoice").GetBoolean().ShouldBeTrue();
        choice.GetProperty("accessToken").ValueKind.ShouldBe(JsonValueKind.Null);
        SetCookie(response).ShouldBeNull();
        var clinics = choice.GetProperty("clinics").EnumerateArray().ToDictionary(
            c => c.GetProperty("accountId").GetInt64(), c => c.GetProperty("clinicName").GetString());
        clinics.Keys.ShouldBe(new[] { doctor.Id, receptionist.Id, applicant.Id }, ignoreOrder: true);
        clinics[doctor.Id].ShouldBe(first.Name);
        clinics[applicant.Id].ShouldBeNull();

        var ticket = choice.GetProperty("ticket").GetString();
        using var notOffered = await PostAsync("SelectClinic", new { ticket, accountId = stranger.Id });
        notOffered.IsSuccessStatusCode.ShouldBeFalse();

        using var chosen = await PostAsync("SelectClinic", new { ticket, accountId = receptionist.Id });
        Claim(Read(await ResultAsync(chosen)), AbpClaimTypes.TenantId).ShouldBe(second.Id.ToString());

        using var again = await PostAsync("SelectClinic", new { ticket, accountId = doctor.Id });
        again.IsSuccessStatusCode.ShouldBeFalse();

        // "My application" has no tenant
        using var next = await PortalLoginAsync(phone);
        var nextTicket = (await ResultAsync(next)).GetProperty("ticket").GetString();
        using var application = await PostAsync("SelectClinic", new { ticket = nextTicket, accountId = applicant.Id });
        Claim(Read(await ResultAsync(application)), AbpClaimTypes.TenantId).ShouldBeNull();
    }

    [Fact]
    public async Task A_Password_That_A_Doctor_Chose_Should_Not_Hide_Guesses_At_Another_Account()
    {
        // Anyone's phone can be given to a receptionist of another clinic
        const string chosen = "Chosen-2026!";
        var phone = NewPhone();
        var victim = await CreateUserAsync((await CreateTenantAsync()).Id, UserType.Doctor, phone);
        var receptionist = await CreateUserAsync((await CreateTenantAsync()).Id, UserType.Receptionist, phone);
        await ChangeUserAsync(receptionist.Id, user => user.Password = new PasswordHasher<User>().HashPassword(user, chosen));

        (await PortalLoginAsync(phone, chosen)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ChangeUserAsync(victim.Id, _ => { })).AccessFailedCount.ShouldBe(1);

        // Once the owner has proven the phone, their accounts are one person's
        await ChangeUserAsync(receptionist.Id, user => user.IsPhoneNumberConfirmed = true);
        (await PortalLoginAsync(phone, chosen)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ChangeUserAsync(victim.Id, _ => { })).AccessFailedCount.ShouldBe(1);
    }

    [Fact]
    public async Task Refresh_Should_Replace_The_Token_And_Reuse_Should_End_The_Session()
    {
        var (login, user) = await SignInAsync();

        using var refreshed = await RefreshAsync(login);
        var session = await ResultAsync(refreshed);
        session.GetProperty("userId").GetInt64().ShouldBe(user.Id);
        Claim(Read(session), AbpClaimTypes.TenantId).ShouldBe(user.TenantId.ToString());
        var next = Cookie(refreshed);
        next.ShouldNotBe(login);

        // At once, the old token is a repeated request: the first answer may have been lost with a closed page
        using var repeated = await RefreshAsync(login);
        repeated.StatusCode.ShouldBe(HttpStatusCode.OK);
        Cookie(repeated).ShouldNotBe(next);

        await AgeRevocationsAsync(user);
        using var reused = await RefreshAsync(login);
        reused.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var afterReuse = await RefreshAsync(next);
        afterReuse.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Two_Tabs_Refreshing_Together_Should_Stay_Signed_In()
    {
        var (login, _) = await SignInAsync();

        var responses = await Task.WhenAll(RefreshAsync(login), RefreshAsync(login));

        // The browser keeps the cookie of the answer that came last, whichever it was
        foreach (var response in responses)
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            using var after = await RefreshAsync(Cookie(response));
            after.StatusCode.ShouldBe(HttpStatusCode.OK);
        }
    }

    [Fact]
    public async Task Cookie_Actions_Should_Need_The_Custom_Header()
    {
        var (login, _) = await SignInAsync();

        foreach (var action in new[] { "Refresh", "Logout" })
        {
            using var forged = await PostAsync(action, new { client = "portal" }, login, refreshHeader: false);
            forged.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        using var genuine = await RefreshAsync(login);
        genuine.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Only_The_Sites_Of_A_Session_Should_Refresh_Or_End_It()
    {
        var (login, _) = await SignInAsync();

        // The public site, any other site and no Origin at all may not touch a portal session
        foreach (var origin in new[] { PatientOrigin, "https://elsewhere.example.test", "null", null })
        {
            foreach (var action in new[] { "Refresh", "Logout" })
            {
                using var refused = await PostAsync(action, new { client = "portal" }, login, origin: origin);
                refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
                SetCookie(refused).ShouldBeNull();
            }
        }

        using var genuine = await RefreshAsync(login);
        genuine.StatusCode.ShouldBe(HttpStatusCode.OK);

        foreach (var origin in new[] { PortalOrigin, PatientOrigin })
        {
            using var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/TokenAuth/Refresh");
            preflight.Headers.Add("Origin", origin);
            preflight.Headers.Add("Access-Control-Request-Method", "POST");
            using var allowed = await Api.Client.SendAsync(preflight);
            allowed.Headers.GetValues("Access-Control-Allow-Origin").ShouldBe(new[] { origin });
        }
    }

    [Fact]
    public async Task Cookie_Should_Last_As_Long_As_The_Session_Only_When_Remembered()
    {
        var tenant = await CreateTenantAsync();
        var phone = NewPhone();
        var user = await CreateUserAsync(tenant.Id, UserType.Doctor, phone);

        using var forgotten = await PortalLoginAsync(phone);
        Expires(forgotten).ShouldBeNull();
        using var stillForgotten = await RefreshAsync(Cookie(forgotten));
        Expires(stillForgotten).ShouldBeNull();

        using var remembered = await PortalLoginAsync(phone, rememberMe: true);
        ShouldBeIn(Expires(remembered), TimeSpan.FromDays(7));
        using var refreshed = await RefreshAsync(Cookie(remembered));
        ShouldBeIn(Expires(refreshed), TimeSpan.FromDays(7));

        // Near the end of the session the cookie ends with it, whatever the server's time zone
        var end = DateTime.UtcNow.AddHours(1);
        await InUnitOfWorkAsync(async services =>
            await (await services.GetRequiredService<IRepository<RefreshToken, long>>().GetAllAsync())
                .Where(t => t.UserId == user.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.FamilyExpiresAt, end)));
        using var last = await RefreshAsync(Cookie(refreshed));
        ShouldBeIn(Expires(last), TimeSpan.FromHours(1));

        static DateTimeOffset? Expires(HttpResponseMessage response)
        {
            var attribute = SetCookie(response).Split("; ")
                .SingleOrDefault(a => a.StartsWith("expires=", StringComparison.OrdinalIgnoreCase));

            return attribute == null
                ? null
                : DateTimeOffset.Parse(attribute.Substring("expires=".Length), CultureInfo.InvariantCulture);
        }

        static void ShouldBeIn(DateTimeOffset? expires, TimeSpan time)
        {
            (expires.Value - DateTimeOffset.UtcNow - time).Duration().ShouldBeLessThan(TimeSpan.FromMinutes(1));
        }
    }

    [Fact]
    public async Task Failed_Logins_Of_Known_Accounts_Should_Be_Recorded_Without_What_Was_Typed()
    {
        var tenant = await CreateTenantAsync();
        var phone = NewPhone();
        var user = await CreateUserAsync(tenant.Id, UserType.Doctor, phone);

        for (var i = 0; i < 6; i++)
        {
            await FailAsync("PortalLogin", new { login = phone, password = "Wrong-passw0rd" });
        }

        var attempts = await LoginAttemptsAsync();
        var own = attempts.Where(a => a.UserId == user.Id).OrderBy(a => a.Id).ToList();
        own.Select(a => a.Result).ShouldBe(Enumerable.Repeat(AbpLoginResultType.InvalidPassword, 5)
            .Append(AbpLoginResultType.LockedOut));
        own.ShouldAllBe(a => a.TenantId == tenant.Id && a.UserNameOrEmailAddress == null);

        await FailAsync("PortalLogin", new { login = NewPhone(), password = Password });
        (await LoginAttemptsAsync()).Count.ShouldBe(attempts.Count);
    }

    [Fact]
    public async Task Account_Changed_During_The_Check_Should_Get_The_Usual_Failure()
    {
        var tenant = await CreateTenantAsync();
        var phone = NewPhone();
        var user = await CreateUserAsync(tenant.Id, UserType.Doctor, phone);
        var expected = await FailAsync("PortalLogin", new { login = NewPhone(), password = Password });

        // Changed once: checked again, and counted
        ConflictingPasswordHasher.Conflicts = 1;
        (await FailAsync("PortalLogin", new { login = phone, password = ConflictingPasswordHasher.Password }))
            .ShouldBe(expected);
        ConflictingPasswordHasher.Conflicts.ShouldBe(0);
        (await LoginAttemptsAsync()).Count(a => a.UserId == user.Id).ShouldBe(1);

        // Changed every time
        ConflictingPasswordHasher.Conflicts = 100;
        (await FailAsync("PortalLogin", new { login = phone, password = ConflictingPasswordHasher.Password }))
            .ShouldBe(expected);
        ConflictingPasswordHasher.Conflicts.ShouldBe(97);
        ConflictingPasswordHasher.Conflicts = 0;
    }

    [Fact]
    public async Task Old_Login_Should_Be_Gone()
    {
        var paths = new (string, object)[]
        {
            ("/api/TokenAuth/Authenticate", new { userNameOrEmailAddress = "admin", password = Password }),
            ("/api/services/app/Account/IsTenantAvailable", new { tenancyName = "Default" })
        };

        foreach (var (path, body) in paths)
        {
            using var response = await PostAsync(path, body);
            response.StatusCode.ShouldBe(HttpStatusCode.NotFound, path);
        }
    }

    [Fact]
    public async Task Logout_Should_End_The_Session()
    {
        var (login, _) = await SignInAsync();

        using var logout = await PostAsync("Logout", new { client = "portal" }, login);

        logout.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        SetCookie(logout).ToLowerInvariant().ShouldContain("expires=thu, 01 jan 1970");
        SetCookie(logout).ToLowerInvariant().ShouldContain("path=/api/tokenauth");
        using var after = await RefreshAsync(login);
        after.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Password_Change_And_Deactivation_Should_End_The_Session()
    {
        var tenant = await CreateTenantAsync();
        var phone = NewPhone();
        var user = await CreateUserAsync(tenant.Id, UserType.Doctor, phone);
        using var response = await PortalLoginAsync(phone);
        var accessToken = (await ResultAsync(response)).GetProperty("accessToken").GetString();

        using var changed = await PostAsync("/api/services/app/Profile/ChangePassword",
            new { currentPassword = Password, newPassword = Password + "2" }, accessToken: accessToken);
        await ResultAsync(changed);
        using var afterChange = await RefreshAsync(Cookie(response));
        afterChange.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        // Even a change that revoked nothing by itself is noticed at the next refresh
        using var again = await PortalLoginAsync(phone, Password + "2");
        await InUnitOfWorkAsync(async services =>
        {
            using (services.GetRequiredService<Abp.Domain.Uow.IUnitOfWorkManager>().Current.SetTenantId(tenant.Id))
            {
                (await services.GetRequiredService<IRepository<User, long>>().GetAsync(user.Id)).IsActive = false;
                await services.GetRequiredService<Abp.Domain.Uow.IUnitOfWorkManager>().Current.SaveChangesAsync();
                return true;
            }
        });
        using var afterDeactivation = await RefreshAsync(Cookie(again));
        afterDeactivation.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Clinic_Made_Through_The_Api_Should_Have_An_Admin_Who_Can_Sign_In()
    {
        using var hostLogin = await PortalLoginAsync("admin");
        var accessToken = (await ResultAsync(hostLogin)).GetProperty("accessToken").GetString();
        var phone = NewPhone();
        var name = "c" + Guid.NewGuid().ToString("N");

        foreach (var badPhone in new[] { null, "12345" })
        {
            using var refused = await CreateAsync(badPhone);
            refused.IsSuccessStatusCode.ShouldBeFalse();
        }

        // The person is told what is wrong, not that something failed inside
        using (var refused = await CreateAsync("12345"))
        {
            var body = await refused.Content.ReadFromJsonAsync<JsonElement>();
            // Arabic is the default language
            body.GetProperty("error").GetProperty("validationErrors")[0].GetProperty("message").GetString()
                .ShouldBe("أدخل رقم موبايل مصري صحيح.");
        }

        using var created = await CreateAsync(phone);
        var tenantId = (await ResultAsync(created)).GetProperty("id").GetInt32();

        using var login = await PortalLoginAsync(phone);
        var session = await ResultAsync(login);
        session.GetProperty("userType").GetString().ShouldBe("Doctor");
        Claim(Read(session), AbpClaimTypes.TenantId).ShouldBe(tenantId.ToString());

        Task<System.Net.Http.HttpResponseMessage> CreateAsync(string adminPhoneNumber)
        {
            return PostAsync("/api/services/app/Tenant/Create", new
            {
                tenancyName = name,
                name,
                adminEmailAddress = "admin@" + name + ".test",
                adminPassword = Password,
                adminPhoneNumber,
                isActive = true
            }, accessToken: accessToken);
        }
    }

    [Fact]
    public async Task Logins_Should_Not_Be_Audited()
    {
        var (login, _) = await SignInAsync();
        using var refreshed = await RefreshAsync(login);

        var audited = await InUnitOfWorkAsync(async services =>
            await (await services.GetRequiredService<IRepository<AuditLog, long>>().GetAllAsync())
                .Where(a => a.ServiceName.Contains("TokenAuth"))
                .CountAsync());

        audited.ShouldBe(0);
    }

    private Task<List<UserLoginAttempt>> LoginAttemptsAsync()
    {
        return InUnitOfWorkAsync(async services =>
        {
            var unitOfWork = services.GetRequiredService<Abp.Domain.Uow.IUnitOfWorkManager>().Current;
            using (unitOfWork.DisableFilter(Abp.Domain.Uow.AbpDataFilters.MayHaveTenant))
            {
                return await (await services.GetRequiredService<IRepository<UserLoginAttempt, long>>().GetAllAsync())
                    .AsNoTracking()
                    .ToListAsync();
            }
        });
    }

    private Task<User> ChangeUserAsync(long userId, Action<User> change)
    {
        return InUnitOfWorkAsync(async services =>
        {
            var user = await services.GetRequiredService<IRepository<User, long>>().GetAll()
                .IgnoreQueryFilters().SingleAsync(u => u.Id == userId);
            change(user);
            return user;
        });
    }

    private async Task<(string Cookie, User User)> SignInAsync()
    {
        var tenant = await CreateTenantAsync();
        var phone = NewPhone();
        var user = await CreateUserAsync(tenant.Id, UserType.Doctor, phone);
        using var response = await PortalLoginAsync(phone);
        await ResultAsync(response);

        return (Cookie(response), user);
    }

    /// <summary>Moves the user's replaced tokens out of the window in which a repeat is forgiven.</summary>
    private Task<int> AgeRevocationsAsync(User user)
    {
        return InUnitOfWorkAsync(async services =>
            await (await services.GetRequiredService<IRepository<RefreshToken, long>>().GetAllAsync())
                .Where(t => t.UserId == user.Id && t.RevokedAt != null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, t => t.RevokedAt.Value.AddMinutes(-1))));
    }

    /// <returns>Status and body of a login that must fail, after checking that it was not answered early.</returns>
    private async Task<(HttpStatusCode, string)> FailAsync(string action, object body)
    {
        var started = Stopwatch.StartNew();
        using var response = await PostAsync(action, body);

        started.Elapsed.ShouldBeGreaterThan(TimeSpan.FromMilliseconds(FailureDelayMilliseconds * 0.95));
        response.IsSuccessStatusCode.ShouldBeFalse();
        SetCookie(response).ShouldBeNull();

        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }
}

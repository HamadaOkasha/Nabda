using Abp.Authorization;
using Abp.Authorization.Users;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nabda.Authorization.Login;
using Nabda.Authorization.Users;
using Shouldly;
using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Api.Tests;

[Collection(ApiCollection.Name)]
public class KnownDevice_Tests : ApiTestBase
{
    private const string Wrong = "Wrong-passw0rd";

    public KnownDevice_Tests(ApiFixture api)
        : base(api)
    {
    }

    [Fact]
    public async Task A_Login_Should_Set_A_Protected_Device_Cookie_That_Is_Stored_Hashed()
    {
        var (phone, user) = await CreateDoctorAsync();

        using var response = await PortalLoginAsync(phone);

        var cookie = DeviceSetCookie(response);
        cookie.ShouldStartWith("nabda_dev_portal=");
        var attributes = cookie.ToLowerInvariant().Split("; ").Skip(1).ToList();
        attributes.ShouldContain("httponly");
        attributes.ShouldContain("secure");
        attributes.ShouldContain("samesite=strict");
        attributes.ShouldContain("path=/api/tokenauth");
        attributes.ShouldContain(a => a.StartsWith("expires="));

        var secret = cookie.Split(';')[0].Split('=')[1];
        var device = (await DevicesAsync(user.Id)).ShouldHaveSingleItem();
        device.TokenHash.ShouldBe(SecretToken.Hash(secret));
    }

    [Fact]
    public async Task Strangers_Should_Not_Lock_Out_A_Known_Device()
    {
        var (phone, user) = await CreateDoctorAsync();
        var device = await LoginAsync(phone);
        var expected = await FailureAsync(NewPhone(), Password, null);

        for (var i = 0; i < 5; i++)
        {
            (await FailureAsync(phone, Wrong, null)).ShouldBe(expected);
        }

        // Locked for a stranger, with the right password too, and for a made-up cookie
        (await FailureAsync(phone, Password, null)).ShouldBe(expected);
        (await FailureAsync(phone, Password, "nabda_dev_portal=" + SecretToken.Create())).ShouldBe(expected);

        device = await LoginAsync(phone, device);

        // The lockout still holds for everyone else, and the cookie changes with each login
        (await FailureAsync(phone, Password, null)).ShouldBe(expected);
        await LoginAsync(phone, device);
    }

    [Fact]
    public async Task A_Known_Device_Should_Count_Its_Own_Failures_And_Be_Forgotten_At_The_Limit()
    {
        var (phone, user) = await CreateDoctorAsync();
        var device = await LoginAsync(phone);
        var expected = await FailureAsync(NewPhone(), Password, null);

        for (var i = 0; i < 5; i++)
        {
            (await FailureAsync(phone, Wrong, device)).ShouldBe(expected);
        }

        (await UserAsync(user)).AccessFailedCount.ShouldBe(0);
        (await DevicesAsync(user.Id)).ShouldBeEmpty();

        // From now on the cookie is a stranger's: the account's five, and then nothing
        for (var i = 0; i < 5; i++)
        {
            (await FailureAsync(phone, Wrong, device)).ShouldBe(expected);
        }

        (await FailureAsync(phone, Password, device)).ShouldBe(expected);
    }

    [Fact]
    public async Task Parallel_Guesses_With_A_Device_Cookie_Should_Be_Counted_Each()
    {
        var (phone, user) = await CreateDoctorAsync();
        var device = await LoginAsync(phone);

        // In rounds: an attempt that waits too long for the lock is refused without being counted
        for (var round = 0; round < 20 && !(await LoginAttemptsAsync(user.Id))
                 .Contains(AbpLoginResultType.LockedOut); round++)
        {
            await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => FailureAsync(phone, Wrong, device)));
        }

        // Five on the device's count and five on the account's, not one of the first five per round
        (await LoginAttemptsAsync(user.Id)).Count(r => r == AbpLoginResultType.InvalidPassword).ShouldBe(10);
        (await DevicesAsync(user.Id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_Device_Cookie_Alone_Should_Give_No_Access()
    {
        var (phone, _) = await CreateDoctorAsync();
        var device = await LoginAsync(phone);

        (await FailureAsync(phone, Wrong, device)).Item1.ShouldNotBe(HttpStatusCode.OK);
        using var refresh = await RefreshAsync(device);
        refresh.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_Device_Of_One_Account_Should_Not_Help_With_Another()
    {
        var (mine, _) = await CreateDoctorAsync();
        var (other, _) = await CreateDoctorAsync();
        var device = await LoginAsync(mine);

        for (var i = 0; i < 5; i++)
        {
            await FailureAsync(other, Wrong, null);
        }

        (await FailureAsync(other, Password, device)).Item1.ShouldNotBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_Password_Change_Should_Forget_The_Device()
    {
        var (phone, user) = await CreateDoctorAsync();
        var device = await LoginAsync(phone);
        await InUnitOfWorkAsync(async services =>
        {
            var unitOfWork = services.GetRequiredService<IUnitOfWorkManager>().Current;
            using (unitOfWork.SetTenantId(user.TenantId))
            {
                var userManager = services.GetRequiredService<UserManager>();
                await userManager.InitializeOptionsAsync(user.TenantId);
                var saved = await userManager.GetUserByIdAsync(user.Id);
                (await userManager.ChangePasswordAsync(saved, Password)).Succeeded.ShouldBeTrue();
                await unitOfWork.SaveChangesAsync();
                return true;
            }
        });

        for (var i = 0; i < 5; i++)
        {
            await FailureAsync(phone, Wrong, null);
        }

        (await FailureAsync(phone, Password, device)).Item1.ShouldNotBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Platform_Staff_Should_Unlock_Accounts_Of_Clinics_And_Staff()
    {
        var (phone, doctor) = await CreateDoctorAsync();
        var staff = await CreateUserAsync(null, UserType.PlatformStaff);
        foreach (var login in new[] { phone, staff.UserName })
        {
            for (var i = 0; i < 5; i++)
            {
                await FailureAsync(login, Wrong, null);
            }

            (await FailureAsync(login, Password, null)).Item1.ShouldNotBe(HttpStatusCode.OK);
        }

        using var admin = await PortalLoginAsync("admin");
        var token = (await ResultAsync(admin)).GetProperty("accessToken").GetString();

        // Not without the permission
        using var own = await PortalLoginAsync((await CreateDoctorAsync()).Phone);
        var doctorToken = (await ResultAsync(own)).GetProperty("accessToken").GetString();
        (await UnlockAsync(doctor, doctorToken)).ShouldNotBe(HttpStatusCode.OK);
        (await UnlockAsync(doctor, null)).ShouldNotBe(HttpStatusCode.OK);
        (await FailureAsync(phone, Password, null)).Item1.ShouldNotBe(HttpStatusCode.OK);

        (await UnlockAsync(doctor, token)).ShouldBe(HttpStatusCode.OK);
        (await UnlockAsync(staff, token)).ShouldBe(HttpStatusCode.OK);

        await LoginAsync(phone);
        await LoginAsync(staff.UserName);
    }

    private async Task<HttpStatusCode> UnlockAsync(User user, string accessToken)
    {
        using var response = await PostAsync(
            "/api/services/app/User/Unlock", new { userId = user.Id, tenantId = user.TenantId },
            accessToken: accessToken);

        return response.StatusCode;
    }

    private async Task<(string Phone, User User)> CreateDoctorAsync()
    {
        var tenant = await CreateTenantAsync();
        var phone = NewPhone();

        return (phone, await CreateUserAsync(tenant.Id, UserType.Doctor, phone));
    }

    private static string DeviceSetCookie(HttpResponseMessage response)
    {
        return response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.SingleOrDefault(v => v.StartsWith("nabda_dev_"))
            : null;
    }

    /// <returns>The device cookie as a browser would send it back.</returns>
    private async Task<string> LoginAsync(string login, string deviceCookie = null)
    {
        using var response = await PostAsync("PortalLogin", new { login, password = Password }, deviceCookie);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        return DeviceSetCookie(response).Split(';')[0];
    }

    private async Task<(HttpStatusCode, string)> FailureAsync(string login, string password, string deviceCookie)
    {
        using var response = await PostAsync("PortalLogin", new { login, password }, deviceCookie);
        DeviceSetCookie(response).ShouldBeNull();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        return (response.StatusCode, body.GetProperty("error").GetProperty("message").GetString());
    }

    private Task<KnownDevice[]> DevicesAsync(long userId)
    {
        return InUnitOfWorkAsync(async services =>
        {
            var repository = services.GetRequiredService<IRepository<KnownDevice, long>>();
            return await (await repository.GetAllAsync()).Where(d => d.UserId == userId).ToArrayAsync();
        });
    }

    private Task<AbpLoginResultType[]> LoginAttemptsAsync(long userId)
    {
        return InUnitOfWorkAsync(async services =>
        {
            var unitOfWork = services.GetRequiredService<IUnitOfWorkManager>().Current;
            var repository = services.GetRequiredService<IRepository<UserLoginAttempt, long>>();
            using (unitOfWork.DisableFilter(AbpDataFilters.MayHaveTenant))
            {
                return await (await repository.GetAllAsync())
                    .Where(a => a.UserId == userId).Select(a => a.Result).ToArrayAsync();
            }
        });
    }

    private Task<User> UserAsync(User user)
    {
        return InUnitOfWorkAsync(async services =>
        {
            var unitOfWork = services.GetRequiredService<IUnitOfWorkManager>().Current;
            using (unitOfWork.SetTenantId(user.TenantId))
            {
                var repository = services.GetRequiredService<IRepository<User, long>>();
                return await (await repository.GetAllAsync()).AsNoTracking().SingleAsync(u => u.Id == user.Id);
            }
        });
    }
}

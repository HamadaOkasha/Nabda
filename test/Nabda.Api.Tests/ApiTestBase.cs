using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Microsoft.AspNetCore.Hosting;
using Nabda.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nabda.Authorization.Users;
using Nabda.MultiTenancy;
using Nabda.Doctors;
using Nabda.PublicPages;
using Nabda.Specialties;
using Shouldly;
using System;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;

namespace Nabda.Api.Tests;

/// <summary>Data and requests for the login tests.</summary>
public abstract class ApiTestBase
{
    protected const string Password = ApiFixture.Password;
    protected const string PortalCookie = "nabda_rt_portal";
    public const string SiteAddress = "https://nabda.example.test";

    public const string PortalOrigin = "https://portal.example.test";
    public const string PatientOrigin = "https://www.example.test";
    public const int FailureDelayMilliseconds = 300;

    /// <summary>A real picture of 24 by 16 pixels.</summary>
    internal static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAABgAAAAQCAYAAAAMJL+VAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAABPSURBVDhPrcyhDQAwEMPAH73LdM6Wx8B6KeCIgefdeRtzzk4ODAYmBwYDkwODgcmBwcDkwGBgcmAwMDkwGBiENoQ2hDaENoQ2hDaENoSyD+lxPC73eFfcAAAAAElFTkSuQmCC");

    protected ApiFixture Api { get; }

    protected ApiTestBase(ApiFixture api)
    {
        Api = api;
    }

    protected static string NewPhone() => "010" + RandomNumberGenerator.GetInt32(100_000_000).ToString("D8");

    protected async Task<T> InUnitOfWorkAsync<T>(Func<IServiceProvider, Task<T>> work)
    {
        using var scope = Api.Services.CreateScope();
        using var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>().Begin();
        var result = await work(scope.ServiceProvider);
        await unitOfWork.CompleteAsync();
        return result;
    }

    protected Task<Tenant> CreateTenantAsync(bool isActive = true)
    {
        var name = "t" + Guid.NewGuid().ToString("N");

        return InUnitOfWorkAsync(async services =>
        {
            var tenant = new Tenant(name, "Clinic " + name) { IsActive = isActive };
            await services.GetRequiredService<IRepository<Tenant>>().InsertAndGetIdAsync(tenant);
            return tenant;
        });
    }

    /// <param name="phone">A local number, stored in its normalized form.</param>
    protected Task<User> CreateUserAsync(
        int? tenantId, UserType type, string phone = null, bool isActive = true, string userName = null)
    {
        userName ??= "u" + Guid.NewGuid().ToString("N");

        return InUnitOfWorkAsync(async services =>
        {
            var unitOfWork = services.GetRequiredService<IUnitOfWorkManager>().Current;
            using (unitOfWork.SetTenantId(tenantId))
            {
                var user = new User
                {
                    TenantId = tenantId,
                    UserType = type,
                    UserName = userName,
                    Name = "Test",
                    Surname = "Test",
                    EmailAddress = userName + "@example.test",
                    PhoneNumber = phone == null ? null : "+2" + phone,
                    IsActive = isActive
                };
                user.SetNormalizedNames();

                var userManager = services.GetRequiredService<UserManager>();
                await userManager.InitializeOptionsAsync(tenantId);
                (await userManager.CreateAsync(user, Password)).Succeeded.ShouldBeTrue();
                await unitOfWork.SaveChangesAsync();

                return user;
            }
        });
    }

    protected async Task<HttpResponseMessage> PostAsync(
        string action, object body, string cookie = null, bool refreshHeader = true, string accessToken = null,
        int? tenantHeader = null, string origin = PortalOrigin)
    {
        var url = action.StartsWith('/') ? action : "/api/TokenAuth/" + action;
        if (tenantHeader != null)
        {
            url += "?Abp-TenantId=" + tenantHeader;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        if (refreshHeader)
        {
            request.Headers.Add("X-Nabda-Refresh", "1");
        }

        if (origin != null)
        {
            request.Headers.Add("Origin", origin);
        }

        if (cookie != null)
        {
            request.Headers.Add("Cookie", cookie);
        }

        if (accessToken != null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        if (tenantHeader != null)
        {
            request.Headers.Add("Abp-TenantId", tenantHeader.ToString());
        }

        return await Api.Client.SendAsync(request);
    }


    protected Task<HttpResponseMessage> PortalLoginAsync(
        string login, string password = Password, bool rememberMe = false, int? tenantHeader = null)
    {
        return PostAsync("PortalLogin", new { login, password, rememberMe }, tenantHeader: tenantHeader);
    }

    protected Task<HttpResponseMessage> RefreshAsync(string cookie, string client = "portal")
    {
        return PostAsync("Refresh", new { client }, cookie, origin: client == "patient" ? PatientOrigin : PortalOrigin);
    }

    protected static async Task<JsonElement> ResultAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());

        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("result");
    }

    protected static string SetCookie(HttpResponseMessage response)
    {
        return response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.SingleOrDefault(v => v.StartsWith("nabda_rt_"))
            : null;
    }

    /// <returns>The cookie as a browser would send it back.</returns>
    protected static string Cookie(HttpResponseMessage response) => SetCookie(response).Split(';')[0];

    protected static JwtSecurityToken Read(JsonElement session)
    {
        return new JwtSecurityTokenHandler().ReadJwtToken(session.GetProperty("accessToken").GetString());
    }

    protected static string Claim(JwtSecurityToken token, string type)
    {
        return token.Claims.SingleOrDefault(c => c.Type == type)?.Value;
    }

    protected async Task<(long UserId, string Token)> CreateDoctorAsync()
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
            var slug = (await services.GetRequiredService<IRepository<Doctor>>().GetAsync(doctorId)).Slug;
            await services.GetRequiredService<IRepository<DoctorSlug>>().InsertAsync(new DoctorSlug { DoctorId = doctorId, Slug = slug });
            await services.GetRequiredService<IRepository<DoctorApplication>>()
                .InsertAsync(new DoctorApplication { DoctorId = doctorId });
            return true;
        });

        return (user.Id, await TokenAsync(await PortalLoginAsync(phone)));
    }

    protected static async Task<string> TokenAsync(HttpResponseMessage login)
    {
        return (await ResultAsync(login)).GetProperty("accessToken").GetString();
    }

    protected async Task<HttpResponseMessage> SendAsync(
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
}

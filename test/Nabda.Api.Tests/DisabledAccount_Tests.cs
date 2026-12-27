using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Microsoft.Extensions.DependencyInjection;
using Nabda.Authorization;
using Nabda.Authorization.Users;
using Shouldly;
using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Api.Tests;

[Collection(ApiCollection.Name)]
public class DisabledAccount_Tests : ApiTestBase
{
    public DisabledAccount_Tests(ApiFixture api)
        : base(api)
    {
    }

    [Fact]
    public async Task A_Token_Of_A_Disabled_Account_Should_Stop_Working_At_Once()
    {
        var staff = await CreateUserAsync(null, UserType.PlatformStaff);
        await InUnitOfWorkAsync(async services =>
        {
            var userManager = services.GetRequiredService<UserManager>();
            await userManager.GrantPermissionAsync(
                await userManager.GetUserByIdAsync(staff.Id),
                services.GetRequiredService<IPermissionManager>().GetPermission(PermissionNames.Platform_Geography));
            return true;
        });
        var token = (await ResultAsync(await PortalLoginAsync(staff.UserName))).GetProperty("accessToken").GetString();

        // One needs a permission, the other only a signed-in user
        const string permitted = "/api/services/app/GeoUnit/GetAll";
        var signedIn = "/api/files/" + Guid.NewGuid();
        (await GetAsync(permitted, token)).ShouldBe(HttpStatusCode.OK);
        (await GetAsync(signedIn, token)).ShouldBe(HttpStatusCode.NotFound);

        await SetActiveAsync(staff.Id, false);
        (await GetAsync(permitted, token)).ShouldBe(HttpStatusCode.Unauthorized);
        (await GetAsync(signedIn, token)).ShouldBe(HttpStatusCode.Unauthorized);

        await SetActiveAsync(staff.Id, true);
        (await GetAsync(permitted, token)).ShouldBe(HttpStatusCode.OK);
    }

    private Task<bool> SetActiveAsync(long userId, bool isActive)
    {
        return InUnitOfWorkAsync(async services =>
        {
            (await services.GetRequiredService<IRepository<User, long>>().GetAsync(userId)).IsActive = isActive;
            return true;
        });
    }

    private async Task<HttpStatusCode> GetAsync(string url, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return (await Api.Client.SendAsync(request)).StatusCode;
    }
}

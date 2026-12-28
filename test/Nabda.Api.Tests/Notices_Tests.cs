using Abp;
using Abp.Dependency;
using Abp.RealTime;
using Microsoft.Extensions.DependencyInjection;
using Nabda.Doctors;
using Nabda.Notifications;
using Shouldly;
using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Api.Tests;

/// <summary>The notices of a signed-in user, who may have no permission at all.</summary>
[Collection(ApiCollection.Name)]
public class Notices_Tests : ApiTestBase
{
    private const string Service = "/api/services/app/Notice/";

    public Notices_Tests(ApiFixture api)
        : base(api)
    {
    }

    [Fact]
    public async Task An_Applicant_Should_Read_Their_Own_In_Their_Language()
    {
        var (userId, token) = await CreateDoctorAsync();
        var (_, other) = await CreateDoctorAsync();
        await SendNoticeAsync(userId, DoctorMessage.DocumentRejected, new NoticeData(Document: DocumentType.SyndicateCard));
        await SendNoticeAsync(userId, DoctorMessage.DocumentExpiring, new NoticeData(Date: new DateOnly(2030, 1, 7)));

        (await UnreadAsync(token)).ShouldBe(2);
        (await UnreadAsync(other)).ShouldBe(0);
        var items = (await GetAllAsync(token)).GetProperty("items");
        items[0].GetProperty("date").GetString().ShouldBe("2030-01-07");
        var rejected = items[1];
        rejected.GetProperty("title").GetString().ShouldNotBe("Document not accepted");
        rejected.GetProperty("document").GetString().ShouldNotContain("DocumentType");
        await ChooseAsync(token, "en");
        rejected = (await GetAllAsync(token)).GetProperty("items")[1];
        rejected.GetProperty("title").GetString().ShouldBe("Document not accepted");
        rejected.GetProperty("document").GetString().ShouldBe("Syndicate card");

        // Someone else's id does nothing
        var id = rejected.GetProperty("id").GetString();
        (await MarkAsync(other, id)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await UnreadAsync(token)).ShouldBe(2);
        (await MarkAsync(token, id)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await UnreadAsync(token)).ShouldBe(1);
        (await SendAsync(HttpMethod.Post, Service + "MarkAllRead", token)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await UnreadAsync(token)).ShouldBe(0);
        (await GetAllAsync(token)).GetProperty("totalCount").GetInt32().ShouldBe(2);

        foreach (var method in new[] { "GetAll", "GetUnreadCount" })
        {
            (await SendAsync(HttpMethod.Get, Service + method, null)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }
    }

    [Fact]
    public async Task A_Connection_That_Fails_Should_Not_Lose_The_Notice()
    {
        var (userId, token) = await CreateDoctorAsync();
        // Nobody is behind this connection
        var clients = IocManager.Instance.Resolve<IOnlineClientManager>();
        var client = new OnlineClient(Guid.NewGuid().ToString("N"), "127.0.0.1", null, userId);
        await clients.AddAsync(client);
        try
        {
            await SendNoticeAsync(userId, DoctorMessage.LicenseAccepted, new NoticeData());
        }
        finally
        {
            await clients.RemoveAsync(client);
        }

        (await UnreadAsync(token)).ShouldBe(1);
    }

    private Task SendNoticeAsync(long userId, DoctorMessage message, NoticeData data)
    {
        return Api.Services.GetRequiredService<UserNotices>().SendAsync(
            Random.Shared.NextInt64(1L << 40, 1L << 50), Notices.For(message), null, new[] { userId }, data);
    }

    private async Task<int> UnreadAsync(string token)
    {
        return (await ResultAsync(await SendAsync(HttpMethod.Get, Service + "GetUnreadCount", token))).GetInt32();
    }

    private async Task<JsonElement> GetAllAsync(string token)
    {
        return await ResultAsync(await SendAsync(HttpMethod.Get, Service + "GetAll?maxResultCount=10", token));
    }

    private Task<HttpResponseMessage> MarkAsync(string token, string id)
    {
        return SendAsync(HttpMethod.Post, Service + "MarkRead", token, JsonContent.Create(new { id }));
    }

    private async Task ChooseAsync(string token, string language)
    {
        (await SendAsync(HttpMethod.Post, "/api/services/app/Profile/ChangeLanguage", token,
            JsonContent.Create(new { languageName = language }))).StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}

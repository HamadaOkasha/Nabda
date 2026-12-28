using Shouldly;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Api.Tests;

[Collection(ApiCollection.Name)]
public class UserLanguage_Tests : ApiTestBase
{
    public UserLanguage_Tests(ApiFixture api)
        : base(api)
    {
    }

    [Fact]
    public async Task A_New_User_Should_Start_In_Arabic_And_Keep_What_They_Choose()
    {
        var (_, token) = await CreateDoctorAsync();

        // The browser holds English, from before or from another site on the same host name
        (await LanguageAsync(token, header: "en", cookie: "en")).ShouldBe("ar");

        await ChooseAsync(token, "en");
        (await LanguageAsync(token, header: "ar", cookie: "ar")).ShouldBe("en");

        await ChooseAsync(token, "ar");
        (await LanguageAsync(token, header: "en", cookie: "en")).ShouldBe("ar");
        (await LanguageAsync(token, header: "en", cookie: "en")).ShouldBe("ar");
    }

    [Fact]
    public async Task A_Visitor_Should_Get_Arabic_Unless_The_Portal_Asks_For_English()
    {
        (await LanguageAsync()).ShouldBe("ar");
        (await LanguageAsync(cookie: "en")).ShouldBe("ar");
        (await LanguageAsync(header: "en")).ShouldBe("en");
    }

    private async Task ChooseAsync(string token, string language)
    {
        // At its start the portal sends the token only, also when the browser holds an anti-forgery cookie
        using var response = await PostAsync(
            "/api/services/app/Profile/ChangeLanguage", new { languageName = language },
            cookie: "XSRF-TOKEN=old", accessToken: token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private async Task<string> LanguageAsync(string token = null, string header = null, string cookie = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/AbpUserConfiguration/GetAll");
        request.Headers.Add("Accept-Language", "en");
        if (header != null)
        {
            request.Headers.Add(".AspNetCore.Culture", header);
        }

        if (cookie != null)
        {
            request.Headers.Add("Cookie", $".AspNetCore.Culture=c%3D{cookie}%7Cuic%3D{cookie}");
        }

        if (token != null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        using var response = await Api.Client.SendAsync(request);
        return (await ResultAsync(response)).GetProperty("localization").GetProperty("currentLanguage")
            .GetProperty("name").GetString();
    }
}

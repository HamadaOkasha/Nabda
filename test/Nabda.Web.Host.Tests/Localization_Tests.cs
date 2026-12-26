using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Localization;
using Nabda.Web.Host.Startup;
using Shouldly;
using Xunit;

namespace Nabda.Web.Host.Tests;

public class Localization_Tests
{
    [Fact]
    public void The_Browser_Language_Should_Not_Choose_The_Language()
    {
        var options = new RequestLocalizationOptions();

        LocalizationConfigurer.IgnoreBrowserLanguage(options);

        options.RequestCultureProviders.ShouldNotContain(p => p is AcceptLanguageHeaderRequestCultureProvider);
        options.RequestCultureProviders.ShouldContain(p => p is CookieRequestCultureProvider);
    }
}

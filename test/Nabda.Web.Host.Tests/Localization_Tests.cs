using Abp.AspNetCore.Localization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Localization;
using Nabda.Web.Host.Startup;
using Shouldly;
using Xunit;

namespace Nabda.Web.Host.Tests;

public class Localization_Tests
{
    [Fact]
    public void Only_The_User_And_The_Portal_Should_Choose_The_Language()
    {
        var options = new RequestLocalizationOptions();
        options.RequestCultureProviders.Insert(1, new AbpUserRequestCultureProvider());

        LocalizationConfigurer.UseChosenLanguage(options);

        options.RequestCultureProviders.ShouldNotContain(p => p is AcceptLanguageHeaderRequestCultureProvider);
        options.RequestCultureProviders.ShouldNotContain(p => p is CookieRequestCultureProvider);
        options.RequestCultureProviders.ShouldNotContain(p => p is AbpUserRequestCultureProvider);
        options.RequestCultureProviders[1].ShouldBeOfType<UserLanguageProvider>();
    }
}

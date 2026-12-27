using Abp.Configuration;
using Abp.Localization;
using Microsoft.EntityFrameworkCore;
using Nabda.EntityFrameworkCore;
using Nabda.EntityFrameworkCore.Seed.Host;
using Shouldly;
using System.Linq;
using Xunit;

namespace Nabda.Tests.Seed;

public class DefaultLanguage_Tests : NabdaTestBase
{
    [Fact]
    public void A_New_Database_Should_Offer_Arabic_And_English_With_Arabic_By_Default()
    {
        UsingDbContext(null, context =>
        {
            ActiveLanguages(context).ShouldBe(new[] { "ar", "en" });
            DefaultOf(context, null).ShouldBe("ar");
        });
    }

    [Fact]
    public void An_Older_Database_Should_Be_Moved_To_Arabic_Once()
    {
        // As an earlier version seeded it, with choices saved by a tenant and by a user
        UsingDbContext(null, context =>
        {
            context.Languages.Add(new ApplicationLanguage(null, "fr", "Français", "famfamfam-flags fr"));
            context.Settings.IgnoreQueryFilters()
                .Single(s => s.Name == LocalizationSettingNames.DefaultLanguage && s.TenantId == null && s.UserId == null)
                .Value = "en";
            context.Settings.Add(new Setting(1, null, LocalizationSettingNames.DefaultLanguage, "fr"));
            context.Settings.Add(new Setting(1, 2, LocalizationSettingNames.DefaultLanguage, "en"));
        });

        Seed();

        UsingDbContext(null, context =>
        {
            ActiveLanguages(context).ShouldBe(new[] { "ar", "en" });
            context.Languages.IgnoreQueryFilters().Single(l => l.Name == "fr").IsDisabled.ShouldBeTrue();
            DefaultOf(context, null).ShouldBe("ar");
            DefaultOf(context, 1).ShouldBe("ar");
            context.Settings.IgnoreQueryFilters().Single(s => s.UserId == 2).Value.ShouldBe("en");
        });

        // A default chosen after the upgrade stays
        UsingDbContext(null, context => context.Settings.IgnoreQueryFilters()
            .Single(s => s.Name == LocalizationSettingNames.DefaultLanguage && s.TenantId == null).Value = "en");

        Seed();

        UsingDbContext(null, context =>
        {
            DefaultOf(context, null).ShouldBe("en");
            context.Languages.IgnoreQueryFilters().Count().ShouldBe(3);
        });
    }

    private void Seed()
    {
        UsingDbContext(null, context =>
        {
            new DefaultLanguagesCreator(context).Create();
            new DefaultSettingsCreator(context).Create();
        });
    }

    private static string[] ActiveLanguages(NabdaDbContext context)
    {
        return context.Languages.IgnoreQueryFilters().Where(l => !l.IsDisabled).Select(l => l.Name).OrderBy(n => n).ToArray();
    }

    private static string DefaultOf(NabdaDbContext context, int? tenantId)
    {
        return context.Settings.IgnoreQueryFilters()
            .Single(s => s.Name == LocalizationSettingNames.DefaultLanguage && s.TenantId == tenantId && s.UserId == null)
            .Value;
    }
}

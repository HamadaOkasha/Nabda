using Abp.Configuration.Startup;
using Abp.Localization.Dictionaries;
using Abp.Localization.Sources;
using Abp.Localization.Dictionaries.Xml;
using Abp.Reflection.Extensions;

namespace Nabda.Localization;

public static class NabdaLocalizationConfigurer
{
    public static void Configure(ILocalizationConfiguration localizationConfiguration)
    {
        localizationConfiguration.Sources.Add(
            new DictionaryBasedLocalizationSource(NabdaConsts.LocalizationSourceName,
                new XmlEmbeddedFileLocalizationDictionaryProvider(
                    typeof(NabdaLocalizationConfigurer).GetAssembly(),
                    "Nabda.Localization.SourceFiles"
                )
            )
        );

        // Texts of ASP.NET Boilerplate that it does not ship in Arabic, or that say "tenant" where users expect "doctor"
        localizationConfiguration.Sources.Extensions.Add(
            new LocalizationSourceExtensionInfo("AbpZero",
                new XmlEmbeddedFileLocalizationDictionaryProvider(
                    typeof(NabdaLocalizationConfigurer).GetAssembly(),
                    "Nabda.Localization.AbpExtensions"
                )
            )
        );
    }
}

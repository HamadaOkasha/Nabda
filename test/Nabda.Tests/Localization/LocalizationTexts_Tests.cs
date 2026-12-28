using Abp.Localization;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace Nabda.Tests.Localization;

/// <summary>Fails the build when a text exists in only one language.</summary>
public class LocalizationTexts_Tests : NabdaTestBase
{
    private static readonly string Root = FindRoot();

    private static readonly List<(string Name, string Value)> English = ReadTexts("Nabda.xml");

    private static readonly List<(string Name, string Value)> Arabic = ReadTexts("Nabda-ar.xml");

    [Fact]
    public void Every_Key_Should_Exist_In_Both_Languages()
    {
        English.Select(t => t.Name).Except(Arabic.Select(t => t.Name)).ShouldBeEmpty("Missing in Arabic");
        Arabic.Select(t => t.Name).Except(English.Select(t => t.Name)).ShouldBeEmpty("Missing in English");
    }

    [Fact]
    public void There_Should_Be_No_Duplicate_Keys_Or_Empty_Values()
    {
        foreach (var texts in new[] { English, Arabic })
        {
            texts.GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ShouldBeEmpty();
            texts.Where(t => string.IsNullOrWhiteSpace(t.Value)).Select(t => t.Name).ShouldBeEmpty();
        }
    }

    [Fact]
    public void Both_Languages_Should_Have_The_Same_Placeholders()
    {
        var arabic = Arabic.ToLookup(t => t.Name, t => Placeholders(t.Value));

        English.Where(t => arabic[t.Name].Any(a => a != Placeholders(t.Value))).Select(t => t.Name).ShouldBeEmpty();
    }

    [Fact]
    public void Every_Key_Used_In_The_Code_Should_Exist()
    {
        // 'Key' | localize, (x ? 'Yes' : 'No') | localize, l('Key'), localize('Key'), localizationKey: 'Key' and L("Key")
        var patterns = new[]
        {
            @"'([\w{}]+)'\s*\|\s*localize",
            @"\?\s*'(\w+)'\s*:\s*'\w+'\s*\)\s*\|\s*localize",
            @"\?\s*'\w+'\s*:\s*'(\w+)'\s*\)\s*\|\s*localize",
            @"\b[lL]\(\s*['""]([\w{}]+)['""]\s*[,)]", // Not l('Prefix_' + value)
            @"localizationKey:\s*'([\w{}]+)'",
            @"\blocalize\(\s*'([\w{}]+)'"
        };
        var files = Directory.EnumerateFiles(Path.Combine(Root, "src"), "*.*", new EnumerationOptions { RecurseSubdirectories = true })
            .Where(f => f.EndsWith(".cs") || f.EndsWith(".ts") || f.EndsWith(".html") || f.EndsWith(".js"))
            .Where(f => !Regex.IsMatch(f, @"[\\/](bin|obj|node_modules|wwwroot|Migrations)[\\/]|service-proxies\.ts$"))
            .ToList();

        var used = files
            .SelectMany(f => patterns.SelectMany(p => Regex.Matches(File.ReadAllText(f), p)))
            .Select(m => m.Groups[1].Value)
            .ToHashSet();

        used.Count.ShouldBeGreaterThan(50, "The scan no longer finds the keys");
        used.Except(English.Select(t => t.Name)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Abp")]
    [InlineData("AbpZero")]
    public void The_Framework_Texts_Should_Exist_In_Arabic(string sourceName)
    {
        var source = Resolve<ILocalizationManager>().GetSource(sourceName);

        var arabic = source.GetAllStrings(new CultureInfo("ar"), false).Select(s => s.Name);

        source.GetAllStrings(new CultureInfo("en"), false).Select(s => s.Name).Except(arabic).ShouldBeEmpty();
    }

    /// <summary>A tenant is a doctor. "Tenant" is a technical word that users should never see.</summary>
    [Fact]
    public void Texts_Should_Say_Doctor_Instead_Of_Tenant()
    {
        var framework = Resolve<ILocalizationManager>().GetSource("AbpZero");
        var frameworkTexts = new[] { "en", "ar" }
            .SelectMany(c => framework.GetAllStrings(new CultureInfo(c), false))
            .Select(s => (s.Name, s.Value));

        English.Concat(Arabic).Concat(frameworkTexts)
            .Where(t => Regex.IsMatch(t.Value, "tenan(t|cy)|مستأجر|الإيجار", RegexOptions.IgnoreCase))
            .Select(t => t.Name)
            .ShouldBeEmpty();
    }

    private static string Placeholders(string value)
    {
        return string.Join(",", Regex.Matches(value, @"\{\w+\}").Select(m => m.Value).Distinct().OrderBy(v => v));
    }

    private static List<(string Name, string Value)> ReadTexts(string file)
    {
        var path = Path.Combine(Root, "src", "Nabda.Core", "Localization", "SourceFiles", file);

        return XDocument.Load(path).Descendants("text")
            .Select(e => ((string)e.Attribute("name"), (string)e.Attribute("value") ?? e.Value))
            .ToList();
    }

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "Nabda.sln")))
        {
            directory = directory.Parent;
        }

        return directory.FullName;
    }
}

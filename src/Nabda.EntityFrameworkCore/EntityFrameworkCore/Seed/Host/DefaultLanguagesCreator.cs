using Abp.Localization;
using Abp.MultiTenancy;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;

namespace Nabda.EntityFrameworkCore.Seed.Host;

public class DefaultLanguagesCreator
{
    public static List<ApplicationLanguage> InitialLanguages => GetInitialLanguages();

    private readonly NabdaDbContext _context;

    private static List<ApplicationLanguage> GetInitialLanguages()
    {
        var tenantId = NabdaConsts.MultiTenancyEnabled ? null : (int?)MultiTenancyConsts.DefaultTenantId;
        return new List<ApplicationLanguage>
        {
            new ApplicationLanguage(tenantId, "ar", "العربية", "famfamfam-flags eg"),
            new ApplicationLanguage(tenantId, "en", "English", "famfamfam-flags us")
        };
    }

    public DefaultLanguagesCreator(NabdaDbContext context)
    {
        _context = context;
    }

    public void Create()
    {
        DisableOtherLanguages();
        CreateLanguages();
    }

    /// <summary>
    /// Only Arabic and English are offered. Databases seeded by an earlier version have more languages
    /// and English as the default. The old languages are kept, but disabled. While there is something to
    /// disable, the default is also moved to Arabic, so later changes to the default are left alone.
    /// </summary>
    private void DisableOtherLanguages()
    {
        var offered = InitialLanguages.Select(l => l.Name).ToList();
        var others = _context.Languages.IgnoreQueryFilters()
            .Where(l => !l.IsDisabled && !offered.Contains(l.Name))
            .ToList();
        if (others.Count == 0)
        {
            return;
        }

        others.ForEach(l => l.IsDisabled = true);

        // Earlier versions showed another country's flag for Arabic
        var arabicIcon = InitialLanguages.Single(l => l.Name == NabdaConsts.DefaultLanguage).Icon;
        _context.Languages.IgnoreQueryFilters()
            .Where(l => l.Name == NabdaConsts.DefaultLanguage)
            .ToList()
            .ForEach(l => l.Icon = arabicIcon);

        // Choices saved by users are kept
        var defaults = _context.Settings.IgnoreQueryFilters()
            .Where(s => s.Name == LocalizationSettingNames.DefaultLanguage && s.UserId == null)
            .ToList();
        defaults.ForEach(s => s.Value = NabdaConsts.DefaultLanguage);

        _context.SaveChanges();
    }

    private void CreateLanguages()
    {
        foreach (var language in InitialLanguages)
        {
            AddLanguageIfNotExists(language);
        }
    }

    private void AddLanguageIfNotExists(ApplicationLanguage language)
    {
        if (_context.Languages.IgnoreQueryFilters().Any(l => l.TenantId == language.TenantId && l.Name == language.Name))
        {
            return;
        }

        _context.Languages.Add(language);
        _context.SaveChanges();
    }
}

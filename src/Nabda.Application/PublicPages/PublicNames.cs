using Nabda.Geography;
using System.Collections.Generic;
using System.Globalization;

namespace Nabda.PublicPages;

/// <summary>Names of platform data in the language of a public page.</summary>
internal static class PublicNames
{
    public static string Pick(string arabic, string english)
    {
        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar" || string.IsNullOrWhiteSpace(english)
            ? arabic
            : english;
    }

    /// <summary>From the unit up to its governorate. The parents must be loaded.</summary>
    public static List<string> Places(GeoUnit unit)
    {
        var places = new List<string>();
        for (; unit != null && unit.Level != GeoLevel.Country; unit = unit.Parent)
        {
            places.Add(Pick(unit.NameAr, unit.NameEn));
        }

        return places;
    }
}

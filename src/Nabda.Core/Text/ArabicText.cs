using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Nabda.Text;

public static class ArabicText
{
    /// <summary>
    /// The form of a name used to search and compare it: hamza forms of alef become alef, taa marbuta becomes
    /// haa, alef maqsura becomes yaa, diacritics and tatweel are removed, and Latin letters are lower case.
    /// Changing this needs the stored NormalizedName columns to be rebuilt.
    /// </summary>
    public static string Normalize(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var result = new StringBuilder();
        foreach (var c in WithoutInvalid(text).Normalize(NormalizationForm.FormKC).Where(c => !IsIgnored(c)))
        {
            result.Append(c switch
            {
                'أ' or 'إ' or 'آ' or 'ٱ' => 'ا',
                'ة' => 'ه',
                'ى' => 'ي',
                _ => char.ToLowerInvariant(c)
            });
        }

        return Regex.Replace(result.ToString(), @"\s+", " ").Trim();
    }

    // Text that was cut in the middle of an emoji, for example. The framework refuses to normalize it
    private static string WithoutInvalid(string text)
    {
        return string.Concat(text.EnumerateRunes().Where(r => r != Rune.ReplacementChar && r.Value != 0xFFFE));
    }

    private static bool IsIgnored(char c)
    {
        // Tatweel, the harakat (including combining hamza and madda) and the superscript alef.
        return c == '\u0640' || (c >= '\u064B' && c <= '\u065F') || c == '\u0670';
    }
}

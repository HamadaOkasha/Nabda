using System.Linq;
using System.Text.RegularExpressions;

namespace Nabda.Validation;

/// <summary>
/// Egyptian mobile numbers (010, 011, 012 and 015). They are stored and compared in the form +201xxxxxxxxx.
/// </summary>
public static class PhoneNumbers
{
    private static readonly Regex Mobile = new(@"^(?:\+20|0020|0)(1[0125][0-9]{8})$");

    private static readonly Regex Landline = new(@"^(?:\+20|0020|0)([2-9][0-9]{7,8}|13[0-9]{7})$"); // 013 is Qalyubia

    public static bool TryNormalize(string input, out string normalized)
    {
        return TryNormalize(input, Mobile, out normalized);
    }

    /// <summary>Whether both are the same valid mobile number, however they are written.</summary>
    public static bool AreSame(string first, string second)
    {
        return TryNormalize(first, out var one) && TryNormalize(second, out var other) && one == other;
    }

    /// <summary>A number with its area code, stored in the same form as a mobile number.</summary>
    public static bool TryNormalizeLandline(string input, out string normalized)
    {
        return TryNormalize(input, Landline, out normalized);
    }

    private static bool TryNormalize(string input, Regex pattern, out string normalized)
    {
        var match = pattern.Match(ToPlainDigits(input));
        normalized = match.Success ? "+20" + match.Groups[1].Value : null;

        return match.Success;
    }

    /// <summary>Without spaces, and with Arabic-Indic (U+0660) or Persian (U+06F0) digits as 0 to 9.</summary>
    public static string ToPlainDigits(string input)
    {
        return new string((input ?? "")
            .Where(c => !char.IsWhiteSpace(c))
            .Select(c => c is >= '\u0660' and <= '\u0669' ? (char)('0' + c - '\u0660')
                : c is >= '\u06F0' and <= '\u06F9' ? (char)('0' + c - '\u06F0')
                : c)
            .ToArray());
    }

    /// <summary>For logs: keeps the last three digits. Anything that is not a mobile number is hidden whole.</summary>
    public static string Mask(string phoneNumber)
    {
        return TryNormalize(phoneNumber, out var normalized)
            ? "+201******" + normalized.Substring(normalized.Length - 3)
            : "***";
    }
}

using System.Linq;

namespace Nabda.Validation;

/// <summary>Arabic and other digits as 0 to 9.</summary>
public static class AsciiDigits
{
    public static string From(string text)
    {
        return string.Concat(text.Select(c => char.IsDigit(c) ? (char)('0' + (int)char.GetNumericValue(c)) : c));
    }
}

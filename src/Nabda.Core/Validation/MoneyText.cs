using System.Globalization;
using System.Linq;

namespace Nabda.Validation;

/// <summary>An amount as people type it, also with Arabic digits.</summary>
public static class MoneyText
{
    public static bool TryParse(string text, out decimal amount)
    {
        var plain = string.Concat((text ?? "").Trim()
            .Where(c => c is not (',' or '\u066C')) // Between thousands
            .Select(c => c == '\u066B' ? '.' : char.IsDigit(c) ? (char)('0' + (int)char.GetNumericValue(c)) : c));

        return decimal.TryParse(plain, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount);
    }
}

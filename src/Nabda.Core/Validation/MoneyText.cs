using System.Globalization;
using System.Text.RegularExpressions;

namespace Nabda.Validation;

/// <summary>An amount as people type it, also with Arabic digits.</summary>
public static partial class MoneyText
{
    public static bool TryParse(string text, out decimal amount)
    {
        // The Arabic separators of thousands and of the fraction
        var plain = AsciiDigits.From((text ?? "").Trim()).Replace('\u066C', ',').Replace('\u066B', '.');
        amount = 0;

        // "12,5" is not 125: a comma counts only between thousands
        return Shape().IsMatch(plain) && decimal.TryParse(
            plain.Replace(",", ""), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount);
    }

    [GeneratedRegex(@"^([0-9]+|[0-9]{1,3}(,[0-9]{3})+)(\.[0-9]*)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Shape();
}

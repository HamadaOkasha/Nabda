using Microsoft.EntityFrameworkCore;
using Nabda.Text;
using System.Linq;

namespace Nabda.Doctors;

public static class LicenseNumbers
{
    public const int MaxLength = 32;

    /// <summary>True if saving was refused because another doctor has the number.</summary>
    public static bool IsTaken(DbUpdateException exception)
    {
        return exception.InnerException?.Message.Contains("IX_Doctors_LicenseNumber") == true;
    }

    /// <summary>
    /// The form in which a licence number is stored and compared, so that one licence cannot be claimed twice by
    /// typing it differently: digits of any script become 0 to 9, spaces and separators are removed, and letters
    /// are normalized. Null if nothing is left.
    /// </summary>
    public static string Normalize(string number)
    {
        var result = new string(ArabicText.Normalize(number)
            .Where(char.IsLetterOrDigit)
            .Select(c => char.IsDigit(c) ? (char)('0' + (int)char.GetNumericValue(c)) : char.ToUpperInvariant(c))
            .ToArray());

        return result.Length == 0 ? null : result;
    }
}

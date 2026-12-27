using System.Globalization;
using System.IO;

namespace Nabda.Doctors;

/// <summary>
/// The agreement a doctor accepts before publishing. The text is in the Agreements folder.
/// It is a PLACEHOLDER until the approved one arrives.
/// </summary>
public static class DataProcessingAgreement
{
    /// <summary>Change it with the text: doctors then accept again at their next publish request.</summary>
    public const string CurrentVersion = "placeholder-1";

    /// <summary>In Arabic for an Arabic reader, and otherwise in English.</summary>
    public static string Text
    {
        get
        {
            var language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar" ? "ar" : "en";
            using var stream = typeof(DataProcessingAgreement).Assembly
                .GetManifestResourceStream($"Nabda.Doctors.Agreements.agreement-{language}.txt");
            using var reader = new StreamReader(stream);

            return reader.ReadToEnd();
        }
    }
}

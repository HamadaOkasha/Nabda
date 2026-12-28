using System.Globalization;
using System.IO;

namespace Nabda.Text;

/// <summary>A long text that is a file of this project, one for each language.</summary>
internal static class EmbeddedText
{
    /// <summary>In Arabic for an Arabic reader, and otherwise in English.</summary>
    /// <param name="name">Its folder and first part, such as Doctors.Agreements.agreement for agreement-ar.txt.</param>
    public static string Read(string name)
    {
        var language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar" ? "ar" : "en";
        using var stream = typeof(EmbeddedText).Assembly.GetManifestResourceStream($"Nabda.{name}-{language}.txt");
        using var reader = new StreamReader(stream);

        return reader.ReadToEnd();
    }
}

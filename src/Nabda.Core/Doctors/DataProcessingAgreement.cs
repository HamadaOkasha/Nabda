using Nabda.Text;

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
    public static string Text => EmbeddedText.Read("Doctors.Agreements.agreement");
}

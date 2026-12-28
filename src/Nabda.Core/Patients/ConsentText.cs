using Nabda.Text;

namespace Nabda.Patients;

/// <summary>
/// What a patient agrees to before anything about them is saved. The text is in the Consents folder.
/// It is a PLACEHOLDER until the approved one arrives.
/// </summary>
public static class ConsentText
{
    /// <summary>
    /// Change it with the text, and keep the files of the old version in the history of the repository: a consent names
    /// the version that the patient read.
    /// </summary>
    public const string CurrentVersion = "placeholder-1";

    /// <summary>In Arabic for an Arabic reader, and otherwise in English.</summary>
    public static string Text => EmbeddedText.Read("Patients.Consents.consent");
}

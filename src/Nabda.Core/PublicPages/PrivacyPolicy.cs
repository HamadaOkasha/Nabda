using Nabda.Text;

namespace Nabda.PublicPages;

/// <summary>
/// What visitors read about their data. The text is in the Legal folder. It is a PLACEHOLDER until the approved one
/// arrives: then replace both files and set <see cref="IsApproved"/>.
/// </summary>
public static class PrivacyPolicy
{
    /// <summary>Search engines do not get the page before.</summary>
    public const bool IsApproved = false;

    /// <summary>In Arabic for an Arabic reader, and otherwise in English.</summary>
    public static string Text => EmbeddedText.Read("PublicPages.Legal.privacy");
}

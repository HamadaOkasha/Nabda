using System.Linq;
using System.Text.RegularExpressions;

namespace Nabda.PublicPages;

/// <summary>
/// Where visitors reach the public site and the portal, from the settings App:ServerRootAddress and
/// App:ClientRootAddress.
/// </summary>
public class PublicSiteAddress
{
    private readonly string _portalRoot;

    public PublicSiteAddress(string root, string portalRoot)
    {
        Root = root.TrimEnd('/');
        _portalRoot = portalRoot.TrimEnd('/');
    }

    public string Root { get; }

    /// <summary>The whole address, because the portal can be on another host. It opens in the language of the page.</summary>
    public string DoctorRegistration(string language) => $"{_portalRoot}/account/register?lang={language}";

    /// <summary>Where doctors and receptionists sign in, in the language of the page.</summary>
    public string ClinicLogin(string language) => $"{_portalRoot}/account/login?lang={language}";

    public static string AboutPath(string language) => $"/{language}/about";

    public static string ContactPath(string language) => $"/{language}/contact";

    public static string PrivacyPath(string language) => $"/{language}/privacy";

    /// <summary>The address of a doctor's page, without the root.</summary>
    public static string DoctorPath(string language, string slug) => $"/{language}/doctor/{slug}";

    /// <summary>Where visitors search for a doctor.</summary>
    public static string SearchPath(string language) => $"/{language}/doctors";

    /// <summary>The doctors of a specialty, in one place or in all.</summary>
    /// <param name="specialty">From <see cref="ListSlug"/>, as is the place.</param>
    public static string ListPath(string language, string specialty, string place = null)
    {
        return $"/{language}/specialty/{specialty}" + (place == null ? "" : "/" + place);
    }

    /// <summary>A specialty or place in an address: its English name for people, and its ID, which never changes.</summary>
    public static string ListSlug(string nameEn, int id)
    {
        var words = Regex.Matches((nameEn ?? "").ToLowerInvariant(), "[a-z0-9]+").Select(m => m.Value);

        return string.Join("-", words.Append(id.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    /// <returns>Null if it cannot be one. Compare the slug of what is found, as the name may have changed.</returns>
    public static int? IdOfListSlug(string slug)
    {
        var digits = (slug ?? "").Substring((slug ?? "").LastIndexOf('-') + 1);

        return digits.All(char.IsAsciiDigit) && int.TryParse(digits, out var id) ? id : null;
    }

    /// <summary>Where visitors report a doctor's page.</summary>
    public static string ReportPath(string language, string slug) => $"/{language}/report/{slug}";

    /// <summary>Where patients choose a time.</summary>
    public static string BookPath(string language, string slug) => $"/{language}/book/times/{slug}";

    /// <summary>Where patients find their appointment again. It asks for the number, which is in no address.</summary>
    public static string TrackingPath(string language) => $"/{language}/booking";

    /// <summary>Where patients with an account see their bookings.</summary>
    public static string AccountPath(string language) => $"/{language}/account";

    /// <summary>A new photo has a new ID, so the address never shows an old one.</summary>
    public static string PhotoPath(System.Guid photoId) => $"/public/photos/{photoId}";
}

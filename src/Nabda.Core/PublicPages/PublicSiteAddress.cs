namespace Nabda.PublicPages;

/// <summary>Where visitors reach the public site, from the setting App:ServerRootAddress.</summary>
public class PublicSiteAddress
{
    public PublicSiteAddress(string root)
    {
        Root = root.TrimEnd('/');
    }

    public string Root { get; }

    /// <summary>The address of a doctor's page, without the root.</summary>
    public static string DoctorPath(string language, string slug) => $"/{language}/doctor/{slug}";

    /// <summary>A new photo has a new ID, so the address never shows an old one.</summary>
    public static string PhotoPath(System.Guid photoId) => $"/public/photos/{photoId}";
}

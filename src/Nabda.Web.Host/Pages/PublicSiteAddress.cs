namespace Nabda.Web.Host.Pages
{
    /// <summary>Where visitors reach the public site.</summary>
    public class PublicSiteAddress
    {
        public PublicSiteAddress(string root)
        {
            Root = root.TrimEnd('/');
        }

        public string Root { get; }
    }
}

namespace Nabda.Web.Host.Pages
{
    /// <summary>
    /// How visitors reach Nabda, from App:Contact. What is empty is not shown. The phone and WhatsApp are for a platform
    /// whose staff have not written them in the portal: see <see cref="PublicContacts"/>.
    /// </summary>
    public class ContactOptions
    {
        /// <summary>With the country code, such as +201000000000.</summary>
        public string Phone { get; set; }

        public string WhatsApp { get; set; }

        public string Email { get; set; }
    }
}

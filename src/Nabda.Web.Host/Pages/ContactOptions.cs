namespace Nabda.Web.Host.Pages
{
    /// <summary>How visitors reach Nabda, from App:Contact. What is empty is not shown.</summary>
    public class ContactOptions
    {
        /// <summary>With the country code, such as +201000000000.</summary>
        public string Phone { get; set; }

        public string WhatsApp { get; set; }

        public string Email { get; set; }

        public bool IsEmpty => string.IsNullOrWhiteSpace(Phone + WhatsApp + Email);
    }
}

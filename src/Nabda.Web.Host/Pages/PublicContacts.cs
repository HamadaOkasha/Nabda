using Microsoft.Extensions.Options;
using Nabda.Configuration.Dto;
using Nabda.PublicPages;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages
{
    /// <summary>
    /// How visitors reach Nabda, for the contact page. What the platform's staff wrote comes before App:Contact. The footer
    /// shows only what they wrote, so that they can hide any of it.
    /// </summary>
    public class PublicContacts
    {
        private readonly IPublicDirectoryAppService _directory;
        private readonly ContactOptions _options;

        public PublicContacts(IPublicDirectoryAppService directory, IOptions<ContactOptions> options)
        {
            _directory = directory;
            _options = options.Value;
        }

        public string Email => _options.Email;

        public async Task<ContactLinksDto> GetAsync()
        {
            var links = await _directory.GetContactLinksAsync();
            if (string.IsNullOrEmpty(links.Phone))
            {
                links.Phone = _options.Phone;
            }

            if (string.IsNullOrEmpty(links.WhatsApp) && !string.IsNullOrWhiteSpace(_options.WhatsApp))
            {
                links.WhatsApp = "https://wa.me/" + _options.WhatsApp.TrimStart('+');
            }

            return links;
        }
    }
}

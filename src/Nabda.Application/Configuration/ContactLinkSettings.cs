using Abp.Configuration;
using Nabda.Configuration.Dto;
using System.Threading.Tasks;

namespace Nabda.Configuration;

internal static class ContactLinkSettings
{
    public static async Task<ContactLinksDto> GetContactLinksAsync(this ISettingManager settings)
    {
        return new ContactLinksDto
        {
            Phone = await settings.GetSettingValueForApplicationAsync(AppSettingNames.ContactPhone),
            WhatsApp = await settings.GetSettingValueForApplicationAsync(AppSettingNames.ContactWhatsApp),
            Facebook = await settings.GetSettingValueForApplicationAsync(AppSettingNames.ContactFacebook),
            Instagram = await settings.GetSettingValueForApplicationAsync(AppSettingNames.ContactInstagram),
            TikTok = await settings.GetSettingValueForApplicationAsync(AppSettingNames.ContactTikTok),
            YouTube = await settings.GetSettingValueForApplicationAsync(AppSettingNames.ContactYouTube)
        };
    }
}

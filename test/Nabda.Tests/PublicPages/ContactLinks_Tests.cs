using Nabda.PublicPages;
using Shouldly;
using Xunit;

namespace Nabda.Tests.PublicPages;

public class ContactLinks_Tests
{
    [Theory]
    [InlineData(ContactLink.Facebook, null, "")]
    [InlineData(ContactLink.Facebook, "  ", "")]
    [InlineData(ContactLink.Facebook, " https://www.facebook.com/nabda ", "https://www.facebook.com/nabda")]
    [InlineData(ContactLink.Facebook, "WWW.Facebook.com/nabda", "https://www.facebook.com/nabda")]
    [InlineData(ContactLink.Facebook, "https://facebook.com/?id=5", "https://facebook.com/?id=5")]
    [InlineData(ContactLink.Instagram, "instagram.com/nabda", "https://instagram.com/nabda")]
    [InlineData(ContactLink.TikTok, "https://www.tiktok.com/@nabda", "https://www.tiktok.com/@nabda")]
    [InlineData(ContactLink.YouTube, "https://youtu.be/abc", "https://youtu.be/abc")]
    [InlineData(ContactLink.WhatsApp, "010 1234 5678", "https://wa.me/201012345678")]
    [InlineData(ContactLink.WhatsApp, "٠١٠١٢٣٤٥٦٧٨", "https://wa.me/201012345678")]
    [InlineData(ContactLink.WhatsApp, "https://whatsapp.com/channel/abc", "https://whatsapp.com/channel/abc")]
    [InlineData(ContactLink.Phone, "01012345678", "+201012345678")]
    [InlineData(ContactLink.Phone, "096 5321234", "+20965321234")]
    [InlineData(ContactLink.Phone, "19123", "19123")]
    [InlineData(ContactLink.Phone, "١٩ ١٢٣", "19123")]
    public void What_Visitors_Can_Use_Should_Be_Accepted(ContactLink link, string input, string expected)
    {
        ContactLinks.TryNormalize(link, input, out var normalized).ShouldBeTrue();
        normalized.ShouldBe(expected);
    }

    [Theory]
    [InlineData(ContactLink.Facebook, "nabda")]
    [InlineData(ContactLink.Facebook, "https://www.facebook.com/")]
    [InlineData(ContactLink.Facebook, "http://www.facebook.com/nabda")]
    [InlineData(ContactLink.Facebook, "https://evilfacebook.com/nabda")]
    [InlineData(ContactLink.Facebook, "https://facebook.com.evil.com/nabda")]
    [InlineData(ContactLink.Facebook, "https://facebook.com@evil.com/nabda")]
    [InlineData(ContactLink.Facebook, "https://me@facebook.com/nabda")]
    [InlineData(ContactLink.Facebook, "https://facebook.com:8443/nabda")]
    [InlineData(ContactLink.Facebook, "https://facebook.com/na bda")]
    [InlineData(ContactLink.Facebook, "javascript:alert(1)//facebook.com/")]
    [InlineData(ContactLink.Facebook, "https://instagram.com/nabda")]
    [InlineData(ContactLink.WhatsApp, "12345")]
    [InlineData(ContactLink.Phone, "12345")]
    [InlineData(ContactLink.Phone, "https://wa.me/201012345678")]
    public void Anything_Else_Should_Be_Refused(ContactLink link, string input)
    {
        ContactLinks.TryNormalize(link, input, out _).ShouldBeFalse();
    }
}

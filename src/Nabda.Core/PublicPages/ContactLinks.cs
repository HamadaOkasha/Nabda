using Nabda.Validation;
using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace Nabda.PublicPages;

public enum ContactLink
{
    Phone,
    WhatsApp,
    Facebook,
    Instagram,
    TikTok,
    YouTube
}

/// <summary>
/// How visitors reach Nabda, from the footer of the public site. An address must be on the site of its network, so a
/// mistake cannot send visitors somewhere else. The portal checks the same in ContactLinkValidator: keep them in step.
/// </summary>
public static class ContactLinks
{
    public const int MaxLength = 300;

    private const string Scheme = "https://";

    // Short numbers that are the same from every phone, such as 19123
    private static readonly Regex Hotline = new(@"^1[5-9][0-9]{3}$");

    /// <param name="normalized">A telephone number, or the whole https address. Empty for an empty input, which hides the link.</param>
    public static bool TryNormalize(ContactLink link, string input, out string normalized)
    {
        normalized = "";
        var text = (input ?? "").Trim();
        if (text == "")
        {
            return true;
        }

        if (link == ContactLink.Phone)
        {
            return TryNormalizePhone(text, out normalized);
        }

        if (link == ContactLink.WhatsApp && PhoneNumbers.TryNormalize(text, out var mobile))
        {
            normalized = Scheme + "wa.me/" + mobile.TrimStart('+');
            return true;
        }

        normalized = NormalizeAddress(text, GetHosts(link));
        return normalized != null;
    }

    private static bool TryNormalizePhone(string text, out string normalized)
    {
        var digits = PhoneNumbers.ToPlainDigits(text);
        if (Hotline.IsMatch(digits))
        {
            normalized = digits;
            return true;
        }

        return PhoneNumbers.TryNormalize(text, out normalized) || PhoneNumbers.TryNormalizeLandline(text, out normalized);
    }

    private static string[] GetHosts(ContactLink link)
    {
        return link switch
        {
            ContactLink.WhatsApp => ["wa.me", "whatsapp.com"],
            ContactLink.Facebook => ["facebook.com", "fb.com", "fb.me"],
            ContactLink.Instagram => ["instagram.com"],
            ContactLink.TikTok => ["tiktok.com"],
            ContactLink.YouTube => ["youtube.com", "youtu.be"],
            _ => throw new ArgumentOutOfRangeException(nameof(link))
        };
    }

    /// <returns>Null if it is not an address of a page on one of the hosts.</returns>
    private static string NormalizeAddress(string text, string[] hosts)
    {
        // People copy it without its start
        var address = text.Contains("://") ? text : Scheme + text;
        if (text.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)) ||
            !Uri.TryCreate(address, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort || uri.UserInfo != "" ||
            uri.PathAndQuery == "/" ||
            !hosts.Any(h => uri.Host == h || uri.Host.EndsWith("." + h, StringComparison.Ordinal)) ||
            uri.AbsoluteUri.Length > MaxLength)
        {
            return null;
        }

        return uri.AbsoluteUri;
    }
}

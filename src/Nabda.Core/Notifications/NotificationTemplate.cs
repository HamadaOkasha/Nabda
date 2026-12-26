using Abp.Domain.Entities;
using Nabda.Data;

namespace Nabda.Notifications;

/// <summary>
/// The text of one event in one channel and language, with placeholders such as {Code}. Platform data:
/// it has no data filter.
/// </summary>
/// <remarks>
/// Subject and body must not contain medical information or the specialty of a doctor or clinic:
/// messages are read on lock screens and pass through providers.
/// </remarks>
[PlatformData]
public class NotificationTemplate : Entity
{
    public const int MaxEventTypeLength = 128;
    public const int MaxLanguageLength = 10;
    public const int MaxSubjectLength = 256;
    public const int MaxBodyLength = 2000;

    public string EventType { get; set; }

    public NotificationChannel Channel { get; set; }

    /// <summary>A language name such as "ar" or "en".</summary>
    public string Language { get; set; }

    /// <summary>For email only.</summary>
    public string Subject { get; set; }

    public string Body { get; set; }

    public bool IsActive { get; set; } = true;
}

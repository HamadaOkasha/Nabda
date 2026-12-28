using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Notifications.Dto;

public class MessageTextDto
{
    public string Name { get; set; }

    /// <summary>"ar" or "en".</summary>
    public string Language { get; set; }

    public string Text { get; set; }

    public string DefaultText { get; set; }

    /// <summary>Such as {0}. The text must keep all of them.</summary>
    public List<string> Placeholders { get; set; }
}

public class MessageTextInput
{
    [Required]
    [StringLength(NotificationTemplate.MaxEventTypeLength)]
    public string Name { get; set; }

    [Required]
    [StringLength(2)]
    [RegularExpression("^(ar|en)$")]
    public string Language { get; set; }
}

public class UpdateMessageTextInput : MessageTextInput
{
    public const int MaxTextLength = 500;

    [Required]
    [StringLength(MaxTextLength)]
    public string Text { get; set; }
}

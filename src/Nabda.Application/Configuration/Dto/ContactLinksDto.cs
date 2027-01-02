using Nabda.PublicPages;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Configuration.Dto;

/// <summary>How visitors reach Nabda. What is empty is not shown.</summary>
public class ContactLinksDto
{
    [StringLength(ContactLinks.MaxLength)]
    public string Phone { get; set; }

    [StringLength(ContactLinks.MaxLength)]
    public string WhatsApp { get; set; }

    [StringLength(ContactLinks.MaxLength)]
    public string Facebook { get; set; }

    [StringLength(ContactLinks.MaxLength)]
    public string Instagram { get; set; }

    [StringLength(ContactLinks.MaxLength)]
    public string TikTok { get; set; }

    [StringLength(ContactLinks.MaxLength)]
    public string YouTube { get; set; }
}

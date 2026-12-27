using Nabda.Doctors;
using System.ComponentModel.DataAnnotations;

namespace Nabda.PublicPages.Dto;

public class DoctorPageDto
{
    public string Slug { get; set; }

    /// <summary>The whole address, to copy and share.</summary>
    public string Url { get; set; }

    /// <summary>Whether visitors can open the page now.</summary>
    public bool IsPublic { get; set; }

    /// <summary>A PNG file in base64, large enough to print. It keeps working when the link changes.</summary>
    public string QrCode { get; set; }
}

public class ChangeSlugInput
{
    /// <summary>Small English letters, digits and single hyphens between them.</summary>
    [Required]
    [StringLength(Doctor.MaxSlugLength, MinimumLength = DoctorSlugManager.MinLength)]
    public string Slug { get; set; }
}

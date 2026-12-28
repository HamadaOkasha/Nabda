using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Configuration.Dto;

/// <summary>A whole number that applies to the whole platform.</summary>
public class PlatformSettingDto
{
    [Required]
    [StringLength(128)]
    public string Name { get; set; }

    public int Value { get; set; }

    public int Min { get; set; }

    public int Max { get; set; }
}

public class UpdatePlatformSettingsInput
{
    [Required]
    [MaxLength(NabdaConsts.MaxPageSize)]
    public List<PlatformSettingDto> Settings { get; set; }
}

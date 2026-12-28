using Abp.Localization;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Users.Dto;

public class ChangeUserLanguageDto
{
    [Required]
    [StringLength(ApplicationLanguage.MaxNameLength)]
    public string LanguageName { get; set; }
}
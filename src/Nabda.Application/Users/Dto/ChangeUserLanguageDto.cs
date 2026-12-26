using System.ComponentModel.DataAnnotations;

namespace Nabda.Users.Dto;

public class ChangeUserLanguageDto
{
    [Required]
    public string LanguageName { get; set; }
}
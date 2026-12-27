using Abp.Localization;

namespace Nabda.Localization;

/// <summary>
/// Validation messages in the language of the current request, for ErrorMessageResourceName.
/// {1} and {2} are the limits of the rule. {0}, the English property name, is never used.
/// </summary>
public static class ValidationTexts
{
    public static string Required => Get("ThisFieldIsRequired");

    public static string InvalidEmailAddress => Get("InvalidEmailAddress");

    public static string InvalidPattern => Get("InvalidPattern");

    public static string InvalidTenancyName => Get("InvalidTenancyName");

    public static string InvalidSorting => Get("InvalidSorting");

    public static string MaxLength => Get("ValidationMaxLength");

    public static string MinLength => Get("ValidationMinLength");

    public static string Length => Get("ValidationLength");

    public static string Range => Get("ValidationRange");

    private static string Get(string name)
    {
        return LocalizationHelper.GetString(NabdaConsts.LocalizationSourceName, name);
    }
}

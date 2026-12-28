using Nabda.Localization;
using System;
using System.ComponentModel.DataAnnotations;
using System.Linq;

namespace Nabda.Validation;

/// <summary>
/// Sorting is passed to Dynamic LINQ, so only "Field [ASC|DESC]" of the listed fields, comma separated.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class AllowedSortingAttribute : ValidationAttribute
{
    private readonly string[] _fields;

    public AllowedSortingAttribute(params string[] fields)
    {
        _fields = fields;
        ErrorMessageResourceType = typeof(ValidationTexts);
        ErrorMessageResourceName = nameof(ValidationTexts.InvalidSorting);
    }

    public override bool IsValid(object value)
    {
        var sorting = value as string;

        return string.IsNullOrEmpty(sorting) || sorting.Split(',').All(IsAllowed);
    }

    private bool IsAllowed(string part)
    {
        var words = part.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        return (words.Length == 1 || words.Length == 2 && IsDirection(words[1]))
            && _fields.Contains(words[0], StringComparer.OrdinalIgnoreCase);
    }

    private static bool IsDirection(string word)
    {
        return word.Equals("ASC", StringComparison.OrdinalIgnoreCase) || word.Equals("DESC", StringComparison.OrdinalIgnoreCase);
    }
}

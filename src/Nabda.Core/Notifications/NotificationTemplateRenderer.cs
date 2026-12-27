using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Nabda.Notifications;

public static class NotificationTemplateRenderer
{
    private static readonly Regex Placeholder = new(@"\{(\w+)\}|[{}]");

    /// <returns>The placeholder names, each once, in the order of the text.</returns>
    public static IEnumerable<string> GetNames(string template)
    {
        return Placeholder.Matches(template)
            .Where(m => m.Groups[1].Success)
            .Select(m => m.Groups[1].Value)
            .Distinct();
    }

    /// <summary>
    /// Replaces each {Name} with its value. A placeholder without a value, or a brace that is not part
    /// of a placeholder, is an error. The message of the exception never holds a value.
    /// </summary>
    public static string Render(string template, IReadOnlyDictionary<string, string> values)
    {
        return Placeholder.Replace(template, match =>
        {
            if (!match.Groups[1].Success)
            {
                throw new FormatException("The template has a brace that is not part of a placeholder.");
            }

            var name = match.Groups[1].Value;

            return values.TryGetValue(name, out var value) && !string.IsNullOrEmpty(value)
                ? value
                : throw new FormatException($"The template placeholder '{name}' has no value.");
        });
    }
}

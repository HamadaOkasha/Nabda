using Abp;
using Microsoft.Extensions.Configuration;

namespace Nabda.Configuration;

public static class RequiredConfigurationExtensions
{
    /// <summary>
    /// Reads a value the application cannot run without. The value is never put in the exception message.
    /// </summary>
    public static string GetRequired(this IConfiguration configuration, string key, int minLength = 1)
    {
        var value = configuration[key];
        if (string.IsNullOrWhiteSpace(value) || value.Length < minLength)
        {
            var problem = string.IsNullOrWhiteSpace(value) ? "missing" : $"shorter than {minLength} characters";

            throw new AbpInitializationException(
                $"Configuration value '{key}' is {problem}. " +
                $"Set it with user secrets (Development) or the environment variable '{key.Replace(":", "__")}'.");
        }

        return value;
    }
}

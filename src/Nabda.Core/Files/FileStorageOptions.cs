using Abp;
using System;
using System.IO;
using System.Linq;

namespace Nabda.Files;

public class FileStorageOptions
{
    public const string RootPathKey = "FileStorage:RootPath";

    public string RootPath { get; }

    public FileStorageOptions(string rootPath)
    {
        RootPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootPath));
    }

    /// <summary>
    /// The folder for private files. It must never be one the web server publishes from.
    /// </summary>
    /// <param name="publicFolders">The content root and web root.</param>
    public static FileStorageOptions Create(string configuredPath, bool isDevelopment, params string[] publicFolders)
    {
        if (string.IsNullOrWhiteSpace(configuredPath))
        {
            var localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!isDevelopment || localData.Length == 0)
            {
                throw Refuse("is missing");
            }

            configuredPath = Path.Combine(localData, "Nabda", "Files");
        }

        if (!Path.IsPathFullyQualified(configuredPath))
        {
            throw Refuse("is not a full path");
        }

        var options = new FileStorageOptions(configuredPath);
        if (publicFolders.Where(f => !string.IsNullOrEmpty(f)).Any(f => IsSameOrInside(options.RootPath, f)))
        {
            throw Refuse("is inside the web root or content folder");
        }

        return options;
    }

    private static bool IsSameOrInside(string path, string folder)
    {
        // Case is ignored on every system: refusing too much is the safe mistake
        return WithSeparator(path).StartsWith(WithSeparator(Path.GetFullPath(folder)), StringComparison.OrdinalIgnoreCase);
    }

    private static string WithSeparator(string path)
    {
        return Path.TrimEndingDirectorySeparator(path) + Path.DirectorySeparatorChar;
    }

    private static AbpInitializationException Refuse(string problem)
    {
        return new AbpInitializationException(
            $"Configuration value '{RootPathKey}' {problem}. " +
            $"Set it, for example with the environment variable '{RootPathKey.Replace(":", "__")}', " +
            "to a private folder outside the application.");
    }
}

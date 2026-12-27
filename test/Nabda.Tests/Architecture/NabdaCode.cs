using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System;

namespace Nabda.Tests.Architecture;

/// <summary>The code the guard tests of this folder look at.</summary>
internal static class NabdaCode
{
    private static readonly Assembly[] Assemblies =
    {
        typeof(NabdaCoreModule).Assembly,
        typeof(NabdaApplicationModule).Assembly,
        typeof(EntityFrameworkCore.NabdaEntityFrameworkModule).Assembly,
        typeof(NabdaWebCoreModule).Assembly,
        typeof(Web.Host.Startup.Startup).Assembly
    };

    public static IReadOnlyList<Type> Classes { get; } = Assemblies
        .SelectMany(a => a.GetTypes())
        .Where(t => t.IsClass && !t.IsAbstract)
        .ToList();

    /// <summary>The folder of the solution.</summary>
    public static string Root
    {
        get
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (!File.Exists(Path.Combine(directory.FullName, "Nabda.sln")))
            {
                directory = directory.Parent;
            }

            return directory.FullName;
        }
    }

    /// <summary>The path and text of every hand-written C# file under src.</summary>
    public static IEnumerable<(string File, string Text)> SourceFiles()
    {
        var source = Path.Combine(Root, "src");
        var skipped = new[] { "bin", "obj", "Migrations", "node_modules" };

        return Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories)
            .Select(path => (File: Path.GetRelativePath(source, path).Replace('\\', '/'), Path: path))
            .Where(f => !f.File.Split('/').Intersect(skipped).Any())
            .Select(f => (f.File, File.ReadAllText(f.Path)));
    }
}

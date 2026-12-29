using Abp.Dependency;
using System;
using System.IO;
using System.Threading.Tasks;

namespace Nabda.Files;

public class LocalDiskFileStore : IFileStore, ITransientDependency
{
    private readonly FileStorageOptions _options;
    private readonly FileCipher _cipher;

    public LocalDiskFileStore(FileStorageOptions options, FileCipher cipher)
    {
        _options = options;
        _cipher = cipher;
    }

    public string GetPath(Guid id)
    {
        var name = id.ToString("N");
        return name.Substring(0, 2) + "/" + name;
    }

    public async Task SaveAsync(string storagePath, byte[] content)
    {
        var fullPath = GetFullPath(storagePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath));

        await using var file = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write);
        await file.WriteAsync(_cipher.Close(storagePath, content));
    }

    /// <summary>In memory: files are small, and nothing is sent before all of it is known to be whole.</summary>
    public async Task<Stream> OpenReadAsync(string storagePath)
    {
        var file = await File.ReadAllBytesAsync(GetFullPath(storagePath));

        return new MemoryStream(_cipher.Open(storagePath, file), writable: false);
    }

    public void Delete(string storagePath)
    {
        var fullPath = GetFullPath(storagePath);
        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }
    }

    private string GetFullPath(string storagePath)
    {
        var fullPath = Path.GetFullPath(Path.Combine(_options.RootPath, storagePath));
        // A drive root keeps its separator
        var root = Path.EndsInDirectorySeparator(_options.RootPath)
            ? _options.RootPath
            : _options.RootPath + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(root, StringComparison.Ordinal))
        {
            throw new ArgumentException("The path leaves the file storage folder.", nameof(storagePath));
        }

        return fullPath;
    }
}

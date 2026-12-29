using System;
using System.IO;
using System.Threading.Tasks;

namespace Nabda.Files;

public interface IFileStore
{
    /// <summary>The path <see cref="SaveAsync"/> uses for this id.</summary>
    string GetPath(Guid id);

    Task SaveAsync(string storagePath, byte[] content);

    Task<Stream> OpenReadAsync(string storagePath);

    /// <summary>Does nothing when there is no such file.</summary>
    void Delete(string storagePath);
}

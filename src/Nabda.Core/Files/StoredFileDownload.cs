using System.IO;

namespace Nabda.Files;

public class StoredFileDownload
{
    /// <summary>The caller disposes it.</summary>
    public Stream Content { get; set; }

    public string ContentType { get; set; }

    public string FileName { get; set; }
}

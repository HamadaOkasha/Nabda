using System;

namespace Nabda.Files;

/// <summary>The accepted types, recognized by the first bytes of the content.</summary>
public class FileType
{
    public static readonly FileType Jpeg = new("image/jpeg", "jpg", new byte[] { 0xFF, 0xD8, 0xFF });
    public static readonly FileType Png = new("image/png", "png", new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
    public static readonly FileType Pdf = new("application/pdf", "pdf", "%PDF-"u8.ToArray());

    private static readonly FileType[] All = { Jpeg, Png, Pdf };

    private readonly byte[] _signature;

    public string ContentType { get; }

    public string Extension { get; }

    private FileType(string contentType, string extension, byte[] signature)
    {
        ContentType = contentType;
        Extension = extension;
        _signature = signature;
    }

    public static FileType Detect(ReadOnlySpan<byte> content)
    {
        foreach (var type in All)
        {
            if (content.StartsWith(type._signature))
            {
                return type;
            }
        }

        return null;
    }

    public static FileType FromContentType(string contentType)
    {
        return Array.Find(All, type => type.ContentType == contentType);
    }
}

using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace Nabda.Files;

/// <summary>
/// Takes everything out of a photo that is not the picture, before the public can load it: where and when it was taken,
/// the phone, thumbnails, comments, and whatever follows the end of the picture. The picture itself is not decoded.
/// </summary>
public static class ImageCleaner
{
    /// <summary>Of a JFIF segment without a thumbnail, with its marker.</summary>
    private const int JfifLength = 18;

    private const ushort OrientationTag = 0x0112;

    private static readonly byte[] ExifHeader = "Exif\0\0"u8.ToArray();
    private static readonly string[] KeptPngChunks =
        { "IHDR", "PLTE", "IDAT", "IEND", "tRNS", "cHRM", "gAMA", "sRGB", "iCCP", "sBIT", "pHYs" };

    /// <returns>Null if the content is not a whole JPEG or PNG.</returns>
    public static byte[] Clean(byte[] content)
    {
        try
        {
            var type = FileType.Detect(content);
            return type == FileType.Jpeg ? CleanJpeg(content) : type == FileType.Png ? CleanPng(content) : null;
        }
        catch (ArgumentException) // A length that points outside the file
        {
            return null;
        }
    }

    private static byte[] CleanJpeg(ReadOnlySpan<byte> content)
    {
        using var result = new MemoryStream(content.Length);
        result.Write(content[..2]);
        var position = 2;
        var orientation = (ushort)1;
        var hasPicture = false;
        var body = new MemoryStream(content.Length);

        while (true)
        {
            if (position + 1 >= content.Length || content[position] != 0xFF)
            {
                return null;
            }

            var marker = content[position + 1];
            if (marker == 0xFF) // Fill bytes
            {
                position++;
                continue;
            }

            if (marker == 0xD9)
            {
                break;
            }

            // Only the end marker and restarts, which belong to the picture, have no length
            var length = 2 + BinaryPrimitives.ReadUInt16BigEndian(content.Slice(position + 2, 2));
            if (length < 4)
            {
                return null;
            }

            var segment = content.Slice(position, length);
            position += length;
            if (marker == 0xE1 && orientation == 1)
            {
                orientation = ReadOrientation(segment[4..]);
            }

            if (marker == 0xE0 && segment.Length >= JfifLength && segment[4..].StartsWith("JFIF\0"u8))
            {
                WriteJfif(body, segment);
            }
            else if (IsPictureSegment(marker, segment[4..]))
            {
                body.Write(segment);
            }

            if (marker == 0xDA)
            {
                var end = FindScanEnd(content, position);
                body.Write(content[position..end]);
                position = end;
                hasPicture = true;
            }
        }

        if (!hasPicture)
        {
            return null;
        }

        // Without it, a photo that a phone took upright would lie on its side
        if (orientation != 1)
        {
            WriteOrientation(result, orientation);
        }

        body.WriteTo(result);
        result.Write([0xFF, 0xD9]);
        return result.ToArray();
    }

    /// <summary>Without the thumbnail, which can show what was cut off the picture.</summary>
    private static void WriteJfif(Stream result, ReadOnlySpan<byte> segment)
    {
        result.Write([0xFF, 0xE0, 0, JfifLength - 2]);
        result.Write(segment[4..(JfifLength - 2)]);
        result.Write([0, 0]); // Its width and height
    }

    /// <summary>Tables, frames and scans, with the application data that colours depend on: ICC and Adobe.</summary>
    private static bool IsPictureSegment(byte marker, ReadOnlySpan<byte> data)
    {
        return marker switch
        {
            0xE2 => data.StartsWith("ICC_PROFILE\0"u8),
            0xEE => data.StartsWith("Adobe"u8),
            _ => marker is >= 0xC0 and <= 0xDF
        };
    }

    private static int FindScanEnd(ReadOnlySpan<byte> content, int position)
    {
        while (position + 1 < content.Length)
        {
            // FF 00 is an escaped byte, and D0 to D7 are restarts
            if (content[position] == 0xFF && content[position + 1] is not (0x00 or 0xFF or (>= 0xD0 and <= 0xD7)))
            {
                return position;
            }

            position++;
        }

        return content.Length;
    }

    /// <returns>1, which means upright, unless the data says otherwise.</returns>
    private static ushort ReadOrientation(ReadOnlySpan<byte> data)
    {
        if (!data.StartsWith(ExifHeader) || data.Length < 14)
        {
            return 1;
        }

        var tiff = data[6..];
        var little = tiff[0] == 'I';
        ushort Read16(ReadOnlySpan<byte> bytes) =>
            little ? BinaryPrimitives.ReadUInt16LittleEndian(bytes) : BinaryPrimitives.ReadUInt16BigEndian(bytes);

        var offset = little
            ? BinaryPrimitives.ReadUInt32LittleEndian(tiff[4..])
            : BinaryPrimitives.ReadUInt32BigEndian(tiff[4..]);
        if (offset > tiff.Length - 2)
        {
            return 1;
        }

        var entries = tiff[((int)offset + 2)..];
        var count = Read16(tiff[(int)offset..]);
        for (var i = 0; i < count && entries.Length >= (i + 1) * 12; i++)
        {
            var entry = entries.Slice(i * 12, 12);
            if (Read16(entry) == OrientationTag)
            {
                var value = Read16(entry[8..]);
                return value is >= 1 and <= 8 ? value : (ushort)1;
            }
        }

        return 1;
    }

    private static void WriteOrientation(Stream result, ushort orientation)
    {
        result.Write([0xFF, 0xE1, 0, 34]);
        result.Write(ExifHeader);
        result.Write("MM\0*"u8); // Big endian
        result.Write([0, 0, 0, 8, 0, 1]); // One entry, right after this header
        result.Write([OrientationTag >> 8, OrientationTag & 0xFF, 0, 3, 0, 0, 0, 1, 0, (byte)orientation, 0, 0]);
        result.Write([0, 0, 0, 0]); // No more entries
    }

    private static byte[] CleanPng(ReadOnlySpan<byte> content)
    {
        using var result = new MemoryStream(content.Length);
        result.Write(content[..8]);
        var position = 8;
        var hasPicture = false;

        while (true)
        {
            // Length, name, data and checksum
            var length = BinaryPrimitives.ReadUInt32BigEndian(content.Slice(position, 4));
            if (length > content.Length)
            {
                return null;
            }

            var chunk = content.Slice(position, (int)length + 12);
            var name = Encoding.ASCII.GetString(chunk.Slice(4, 4));
            position += chunk.Length;
            hasPicture |= name == "IDAT";
            if (Array.IndexOf(KeptPngChunks, name) >= 0)
            {
                result.Write(chunk);
            }

            if (name == "IEND")
            {
                return hasPicture ? result.ToArray() : null;
            }
        }
    }
}

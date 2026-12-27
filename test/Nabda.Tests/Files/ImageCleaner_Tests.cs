using Nabda.Files;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

namespace Nabda.Tests.Files;

public class ImageCleaner_Tests
{
    private const string Secret = "GPS-SECRET";

    // Real pictures of 24 by 16 pixels
    public static readonly byte[] Jpeg = Convert.FromBase64String(
        "/9j/4AAQSkZJRgABAQEAYABgAAD/2wBDAAMCAgMCAgMDAwMEAwMEBQgFBQQEBQoHBwYIDAoMDAsKCwsNDhIQDQ4RDgsLEBYQERMUFRUVDA8XGBYUGBIUFRT/2wBDAQMEBAUEBQkFBQkUDQsNFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBT/wAARCAAQABgDASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwD3ivEP2lv+Zc/7ef8A2lXiNFfBcM+Fv+rmbUc0+u+09nze77PlvzRlHfndrXvsfHcT+Kf+seUVsr+pez9py+97TmtyyjLbkV72tv5hRRRX7wfgp//Z");
    public static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAABgAAAAQCAYAAAAMJL+VAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAABPSURBVDhPrcyhDQAwEMPAH73LdM6Wx8B6KeCIgefdeRtzzk4ODAYmBwYDkwODgcmBwcDkwGBgcmAwMDkwGBiENoQ2hDaENoQ2hDaENoSyD+lxPC73eFfcAAAAAElFTkSuQmCC");

    [Fact]
    public void A_Picture_Without_Extras_Should_Stay_As_It_Is()
    {
        ImageCleaner.Clean(Jpeg).ShouldBe(Jpeg);
        ImageCleaner.Clean(Png).ShouldBe(Png);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_Jpeg_Should_Lose_Everything_But_The_Picture_And_Its_Orientation(bool littleEndian)
    {
        var photo = Jpeg[..2]
            .Concat(Segment(0xE1, Exif(6, littleEndian)))
            .Concat(Segment(0xE1, Bytes("http://ns.adobe.com/xap/1.0/\0" + Secret)))
            .Concat(Segment(0xE2, Bytes("MPF\0" + Secret)))
            .Concat(Segment(0xED, Bytes("Photoshop 3.0\0" + Secret)))
            .Concat(Segment(0xFE, Bytes(Secret)))
            .Concat(Jpeg[2..])
            .Concat(Bytes(Secret)) // A phone can add a video after the picture
            .ToArray();

        var clean = ImageCleaner.Clean(photo);

        Text(clean).ShouldNotContain(Secret);
        // Upright on the screen, as the phone took it
        clean.ShouldBe(Jpeg[..2].Concat(Segment(0xE1, Exif(6, false, secret: false))).Concat(Jpeg[2..]));
        ImageCleaner.Clean(clean).ShouldBe(clean);
    }

    [Fact]
    public void A_Jpeg_Should_Lose_The_Thumbnail_Of_Its_First_Segment()
    {
        // Bytes 2 to 19 are the JFIF segment; the last two of them are the size of the thumbnail
        var thumbnail = Bytes(Secret + "12").Concat(Bytes("x")).ToArray();
        var photo = Jpeg[..2]
            .Concat(Segment(0xE0, Jpeg[6..18].Concat(new byte[] { 1, 4 }).Concat(thumbnail).ToArray()))
            .Concat(Jpeg[20..])
            .ToArray();

        ImageCleaner.Clean(photo).ShouldBe(Jpeg);
    }

    [Fact]
    public void A_Progressive_Jpeg_Should_Keep_All_Scans()
    {
        var scan = Segment(0xDA, new byte[] { 1, 1, 0, 0, 63, 0 }).Concat(new byte[] { 1, 0xFF, 0x00, 2, 0xFF, 0xD0, 3 }).ToArray();
        var photo = new byte[] { 0xFF, 0xD8 }.Concat(scan).Concat(Segment(0xC4, new byte[] { 9 })).Concat(scan)
            .Concat(new byte[] { 0xFF, 0xD9 }).ToArray();

        ImageCleaner.Clean(photo).ShouldBe(photo);
    }

    [Fact]
    public void A_Png_Should_Lose_Everything_But_The_Picture()
    {
        var photo = Png[..33] // The signature and the header
            .Concat(Chunk("eXIf")).Concat(Chunk("tEXt")).Concat(Chunk("iTXt")).Concat(Chunk("tIME"))
            .Concat(Png[33..])
            .Concat(Bytes(Secret))
            .ToArray();

        ImageCleaner.Clean(photo).ShouldBe(Png);
    }

    [Fact]
    public void A_Damaged_File_Should_Be_Refused_And_Never_Fail()
    {
        foreach (var picture in new[] { Jpeg, Png })
        {
            for (var length = 0; length < picture.Length; length++)
            {
                ImageCleaner.Clean(picture[..length]).ShouldBeNull();
            }

            // Any wrong byte gives a file or null, and no exception
            for (var i = 0; i < picture.Length; i++)
            {
                var wrong = picture.ToArray();
                wrong[i] = (byte)(wrong[i] ^ 0xFF);
                Should.NotThrow(() => ImageCleaner.Clean(wrong));
            }
        }

        ImageCleaner.Clean(Encoding.ASCII.GetBytes("%PDF-1.7")).ShouldBeNull();
    }

    private static byte[] Exif(byte orientation, bool littleEndian, bool secret = true)
    {
        using var data = new MemoryStream();
        using var writer = new BinaryWriter(data);
        void Write(params int[] values)
        {
            // Pairs of a size and a value
            for (var i = 0; i < values.Length; i += 2)
            {
                var bytes = BitConverter.GetBytes(values[i + 1])[..values[i]];
                writer.Write(littleEndian ? bytes : bytes.Reverse().ToArray());
            }
        }

        writer.Write(Bytes("Exif\0\0" + (littleEndian ? "II" : "MM")));
        Write(2, 42, 4, 8, 2, 1, 2, 0x0112, 2, 3, 4, 1, 2, orientation, 2, 0, 4, 0);
        if (secret)
        {
            writer.Write(Bytes(Secret));
        }

        return data.ToArray();
    }

    private static byte[] Segment(byte marker, byte[] data)
    {
        var length = data.Length + 2;
        return new byte[] { 0xFF, marker, (byte)(length >> 8), (byte)length }.Concat(data).ToArray();
    }

    private static IEnumerable<byte> Chunk(string name)
    {
        return new byte[] { 0, 0, 0, (byte)Secret.Length }.Concat(Bytes(name + Secret)).Concat(new byte[4]);
    }

    private static byte[] Bytes(string text) => Encoding.ASCII.GetBytes(text);

    private static string Text(byte[] bytes) => Encoding.ASCII.GetString(bytes);
}

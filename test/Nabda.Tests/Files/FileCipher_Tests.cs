using Shouldly;
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Nabda.Files;
using Xunit;

namespace Nabda.Tests.Files;

public class FileCipher_Tests : FileStorage_TestBase
{
    [Fact]
    public async Task A_File_Should_Be_Closed_On_The_Disk()
    {
        await SaveAsync(Pdf);

        var kept = File.ReadAllBytes(FilesOnDisk().Single());

        Encoding.Latin1.GetString(kept).ShouldNotContain("%PDF");
    }

    [Fact]
    public async Task A_File_From_Before_Should_Still_Open()
    {
        var saved = await SaveAsync(Pdf);
        File.WriteAllBytes(FilesOnDisk().Single(), Pdf);

        (await ReadAsync(saved.StoragePath)).ShouldBe(Pdf);
    }

    [Fact]
    public async Task A_Changed_Or_Exchanged_File_Should_Not_Open()
    {
        var first = await SaveAsync(Pdf);
        var path = FilesOnDisk().Single();
        var kept = File.ReadAllBytes(path);
        var second = await SaveAsync(Png);
        File.WriteAllBytes(FilesOnDisk().Single(f => f != path), kept);
        kept[^1] ^= 1;
        File.WriteAllBytes(path, kept);

        await Should.ThrowAsync<CryptographicException>(() => ReadAsync(first.StoragePath));
        await Should.ThrowAsync<CryptographicException>(() => ReadAsync(second.StoragePath));

        File.WriteAllBytes(path, kept[..12]);
        await Should.ThrowAsync<CryptographicException>(() => ReadAsync(first.StoragePath));
    }

    [Fact]
    public void The_Same_Content_Should_Look_Different_Each_Time()
    {
        var cipher = Resolve<FileCipher>();

        cipher.Close("a", Pdf).ShouldNotBe(cipher.Close("a", Pdf));
        cipher.Open("a", cipher.Close("a", Array.Empty<byte>())).ShouldBeEmpty();
    }

    private async Task<byte[]> ReadAsync(string path)
    {
        using var content = new MemoryStream();
        await (await Resolve<IFileStore>().OpenReadAsync(path)).CopyToAsync(content);

        return content.ToArray();
    }
}

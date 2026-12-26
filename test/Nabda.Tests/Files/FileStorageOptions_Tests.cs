using Abp;
using Nabda.Files;
using Shouldly;
using System;
using System.IO;
using Xunit;

namespace Nabda.Tests.Files;

public class FileStorageOptions_Tests
{
    private static readonly string Content = Path.Combine(Path.GetTempPath(), "nabda-app");
    private static readonly string Web = Path.Combine(Path.GetTempPath(), "nabda-web");

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void A_Missing_Folder_Should_Be_Refused_Outside_Development(string path)
    {
        Should.Throw<AbpInitializationException>(() => FileStorageOptions.Create(path, false, Content, Web))
            .Message.ShouldContain("FileStorage:RootPath");
    }

    [Fact]
    public void Development_Should_Default_To_Local_Application_Data()
    {
        FileStorageOptions.Create(null, true, Content, Web).RootPath.ShouldBe(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nabda", "Files"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_Public_Folder_Should_Be_Refused(bool isDevelopment)
    {
        var refused = new[]
        {
            Content,
            Content + Path.DirectorySeparatorChar,
            Path.Combine(Content, "wwwroot", "files"),
            Web,
            Path.Combine(Web, "files"),
            Path.Combine(Content.ToUpperInvariant(), "files"),
            Path.Combine(Content + "-files", "..", "nabda-app", "files"),
            "files"
        };

        foreach (var path in refused)
        {
            Should.Throw<AbpInitializationException>(
                () => FileStorageOptions.Create(path, isDevelopment, Content, Web), path);
        }
    }

    [Fact]
    public void A_Folder_That_Only_Shares_The_Start_Of_The_Name_Should_Be_Accepted()
    {
        FileStorageOptions.Create(Content + "-files", false, Content, Web).RootPath.ShouldBe(Content + "-files");
    }
}

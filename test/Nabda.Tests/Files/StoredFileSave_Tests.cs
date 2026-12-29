using Abp.Configuration;
using Abp.Domain.Uow;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Configuration;
using Nabda.Files;
using Shouldly;
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Files;

public class StoredFileSave_Tests : FileStorage_TestBase
{
    public static TheoryData<byte[], string> AcceptedFiles => new()
    {
        { Jpeg, "image/jpeg" },
        { Png, "image/png" },
        { Pdf, "application/pdf" }
    };

    [Theory]
    [MemberData(nameof(AcceptedFiles))]
    public async Task Should_Store_Each_Accepted_Type(byte[] content, string contentType)
    {
        var owner = new StoredFileOwner { TenantId = 1, OwnerDoctorId = 7, UploadedBy = 42 };

        var saved = await Manager.SaveAsync(new MemoryStream(content), FileCategory.DoctorDocument, owner);

        var row = await UsingDbContextAsync(context => context.StoredFiles.SingleAsync(f => f.Id == saved.Id));
        row.Category.ShouldBe(FileCategory.DoctorDocument);
        row.ContentType.ShouldBe(contentType);
        row.Size.ShouldBe(content.Length);
        row.Sha256.ShouldBe(Convert.ToHexString(SHA256.HashData(content)));
        row.TenantId.ShouldBe(1);
        row.OwnerDoctorId.ShouldBe(7);
        row.UploadedBy.ShouldBe(42);
        row.StoragePath.ShouldBe($"{saved.Id.ToString("N").Substring(0, 2)}/{saved.Id:N}");
        using var kept = new MemoryStream();
        await (await Resolve<IFileStore>().OpenReadAsync(row.StoragePath)).CopyToAsync(kept);
        kept.ToArray().ShouldBe(content);
    }

    public static TheoryData<byte[]> RefusedFiles => new()
    {
        Array.Empty<byte>(),
        // A program renamed to .pdf or .jpg
        new byte[] { 0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00 },
        // A web page sent as an image
        Encoding.UTF8.GetBytes("<!DOCTYPE html><script>alert(1)</script>"),
        // The signature must be at the start
        Encoding.ASCII.GetBytes(" %PDF-1.7"),
        // Only part of the PNG signature
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x00 }
    };

    [Theory]
    [MemberData(nameof(RefusedFiles))]
    public async Task Should_Refuse_Other_Content(byte[] content)
    {
        await Should.ThrowAsync<UserFriendlyException>(() => SaveAsync(content));

        await ShouldHaveStoredNothingAsync();
    }

    [Fact]
    public async Task A_Profile_Image_Should_Not_Be_A_Pdf()
    {
        await Should.ThrowAsync<UserFriendlyException>(() => SaveAsync(Pdf, FileCategory.ProfileImage));
        await ShouldHaveStoredNothingAsync();

        await SaveAsync(ImageCleaner_Tests.Png, FileCategory.ProfileImage);
        await Should.ThrowAsync<UserFriendlyException>(() => SaveAsync(Png, FileCategory.ProfileImage)); // Damaged
    }

    [Fact]
    public async Task Should_Refuse_An_Unknown_Category()
    {
        await Should.ThrowAsync<ArgumentOutOfRangeException>(() => SaveAsync(Pdf, (FileCategory)99));
        await ShouldHaveStoredNothingAsync();
    }

    [Fact]
    public async Task Should_Accept_The_Limit_And_Refuse_One_Byte_More()
    {
        (await SaveAsync(PdfOfSize(MaxSize))).Size.ShouldBe(MaxSize);

        await Should.ThrowAsync<UserFriendlyException>(() => SaveAsync(PdfOfSize(MaxSize + 1)));
        FilesOnDisk().Length.ShouldBe(1);
    }

    [Fact]
    public async Task Should_Not_Trust_The_Length_A_Stream_Claims()
    {
        var stream = new LyingStream(PdfOfSize(MaxSize + 1000), claimedLength: 100);

        await Should.ThrowAsync<UserFriendlyException>(
            () => Manager.SaveAsync(stream, FileCategory.DoctorDocument, new StoredFileOwner()));

        stream.BytesRead.ShouldBe(MaxSize + 1);
        await ShouldHaveStoredNothingAsync();
    }

    [Fact]
    public async Task The_Limit_Should_Come_From_The_Setting()
    {
        LoginAsHostAdmin();
        await Resolve<ISettingManager>().ChangeSettingForApplicationAsync(AppSettingNames.MaxFileSizeBytes, "10");

        await SaveAsync(PdfOfSize(10));
        await Should.ThrowAsync<UserFriendlyException>(() => SaveAsync(PdfOfSize(11)));
    }

    [Fact]
    public async Task A_Rollback_Should_Remove_The_File()
    {
        using (Resolve<IUnitOfWorkManager>().Begin())
        {
            await SaveAsync(Pdf);
            FilesOnDisk().Length.ShouldBe(1);
            // Not completed
        }

        await ShouldHaveStoredNothingAsync();
    }

    private async Task ShouldHaveStoredNothingAsync()
    {
        FilesOnDisk().ShouldBeEmpty();
        (await UsingDbContextAsync(context => context.StoredFiles.CountAsync())).ShouldBe(0);
    }

    private static byte[] PdfOfSize(int size)
    {
        var content = new byte[size];
        Pdf.AsSpan(0, Math.Min(size, Pdf.Length)).CopyTo(content);
        return content;
    }

    /// <summary>Like a request whose Content-Length is wrong. Also hands out small pieces.</summary>
    private sealed class LyingStream : MemoryStream
    {
        private readonly long _claimedLength;

        public int BytesRead { get; private set; }

        public LyingStream(byte[] content, long claimedLength)
            : base(content)
        {
            _claimedLength = claimedLength;
        }

        public override long Length => _claimedLength;

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = await base.ReadAsync(buffer[..Math.Min(buffer.Length, 65536)], cancellationToken);
            BytesRead += read;
            return read;
        }
    }
}

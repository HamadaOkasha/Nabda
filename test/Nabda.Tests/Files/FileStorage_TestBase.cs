using Castle.MicroKernel.Registration;
using Microsoft.EntityFrameworkCore;
using Nabda.Files;
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Nabda.Tests.Files;

/// <summary>Stores files in a temporary folder of its own.</summary>
public abstract class FileStorage_TestBase : NabdaTestBase
{
    protected const int MaxSize = 5 * 1024 * 1024;

    protected static readonly byte[] Jpeg = { 0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3 };
    protected static readonly byte[] Png = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2 };
    protected static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n%%EOF");

    protected readonly string Root = Path.Combine(Path.GetTempPath(), "nabda-files-" + Guid.NewGuid().ToString("N"));

    protected StoredFileManager Manager => Resolve<StoredFileManager>();

    protected FileStorage_TestBase()
    {
        LocalIocManager.IocContainer.Register(Component.For<FileStorageOptions>().Instance(new FileStorageOptions(Root)));
    }

    protected string[] FilesOnDisk()
    {
        return Directory.Exists(Root) ? Directory.GetFiles(Root, "*", SearchOption.AllDirectories) : Array.Empty<string>();
    }

    /// <summary>No policy of the application is for it.</summary>
    protected const FileCategory WithoutPolicy = (FileCategory)99;

    protected async Task<StoredFile> SaveAsync(
        byte[] content, FileCategory category = FileCategory.PlatformReceipt, int? tenantId = null)
    {
        return await Manager.SaveAsync(new MemoryStream(content), category, new StoredFileOwner { TenantId = tenantId });
    }

    protected async Task<StoredFile> SaveWithoutPolicyAsync(byte[] content, int? tenantId = null)
    {
        var saved = await SaveAsync(content, tenantId: tenantId);
        await UsingDbContextAsync(async context =>
            (await context.StoredFiles.SingleAsync(f => f.Id == saved.Id)).Category = WithoutPolicy);

        return saved;
    }

    public override void Dispose()
    {
        base.Dispose();
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }
}

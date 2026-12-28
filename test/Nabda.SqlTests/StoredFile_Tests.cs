using Abp.Dependency;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.Events.Bus;
using Abp.Events.Bus.Entities;
using Castle.MicroKernel.Registration;
using Nabda.Auditing;
using Nabda.Files;
using Shouldly;
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

/// <summary>Failures at commit time, which only a real transaction undoes.</summary>
public class StoredFile_Tests : NabdaSqlTestBase, IDisposable
{
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n%%EOF");

    /// <summary>No policy of the application is for it.</summary>
    private const FileCategory WithoutPolicy = (FileCategory)99;

    internal static readonly string Root = Path.Combine(Path.GetTempPath(), "nabda-sql-files-" + Guid.NewGuid().ToString("N"));

    public StoredFile_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
        var iocManager = Resolve<IIocManager>();
        if (!iocManager.IocContainer.Kernel.HasComponent("StoredFileTestsPolicy"))
        {
            // Named, because the test module's convention registration already has the class by its own name
            iocManager.IocContainer.Register(
                Component.For<IFileAccessPolicy>().Instance(new AllowAll()).Named("StoredFileTestsPolicy"));
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }

    private async Task<StoredFile> SaveAsync()
    {
        var file = await Resolve<StoredFileManager>()
            .SaveAsync(new MemoryStream(Pdf), FileCategory.PlatformReceipt, new StoredFileOwner());
        file.Category = WithoutPolicy;

        return file;
    }

    [Fact]
    public async Task A_Failed_Transaction_Should_Leave_No_Row_And_No_File()
    {
        var id = Guid.Empty;
        var path = "";

        await Should.ThrowAsync<InvalidOperationException>(() => InUnitOfWorkAsync(async () =>
        {
            var file = await SaveAsync();
            id = file.Id;
            path = Path.Combine(Root, file.StoragePath);
            await Resolve<IUnitOfWorkManager>().Current.SaveChangesAsync();
            File.Exists(path).ShouldBeTrue();

            throw new InvalidOperationException("later step failed");
        }));

        File.Exists(path).ShouldBeFalse();
        (await InUnitOfWorkAsync(() => Resolve<IRepository<StoredFile, Guid>>().FirstOrDefaultAsync(id))).ShouldBeNull();
    }

    [Fact]
    public async Task A_Log_That_Fails_To_Commit_Should_Stop_The_Download()
    {
        var file = await InUnitOfWorkAsync(SaveAsync);

        // Fires inside the commit, after the row was sent to the database
        using (Resolve<IEventBus>().Register<EntityCreatingEventData<SensitiveAccessLog>>(
            _ => throw new InvalidOperationException("log is down")))
        {
            await Should.ThrowAsync<Exception>(
                () => Resolve<StoredFileManager>().OpenForDownloadAsync(file.Id, 5, null));
        }

        var id = file.Id.ToString();
        (await InUnitOfWorkAsync(() => Resolve<IRepository<SensitiveAccessLog, long>>()
            .CountAsync(l => l.EntityId == id))).ShouldBe(0);

        // With the log working again, the same download succeeds and is committed
        var download = await Resolve<StoredFileManager>().OpenForDownloadAsync(file.Id, 5, null);
        await download.Content.DisposeAsync();
        (await InUnitOfWorkAsync(() => Resolve<IRepository<SensitiveAccessLog, long>>()
            .CountAsync(l => l.EntityId == id))).ShouldBe(1);
    }

    private sealed class AllowAll : IFileAccessPolicy
    {
        public FileCategory Category => WithoutPolicy;

        public Task<bool> CanReadAsync(StoredFile file, long userId, int? tenantId) => Task.FromResult(true);
    }
}

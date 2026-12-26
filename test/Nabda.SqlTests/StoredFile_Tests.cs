using Abp.Dependency;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.Events.Bus;
using Abp.Events.Bus.Entities;
using Abp.Runtime.Security;
using Abp.Runtime.Session;
using Castle.MicroKernel.Registration;
using Nabda.Auditing;
using Nabda.Files;
using Nabda.MultiTenancy;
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

    private static readonly string Root = Path.Combine(Path.GetTempPath(), "nabda-sql-files-" + Guid.NewGuid().ToString("N"));

    public StoredFile_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
        var iocManager = Resolve<IIocManager>();
        if (!iocManager.IsRegistered<FileStorageOptions>())
        {
            iocManager.IocContainer.Register(
                Component.For<FileStorageOptions>().Instance(new FileStorageOptions(Root)),
                Component.For<IFileAccessPolicy>().Instance(new AllowDoctorDocuments()));
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }

    private Task<StoredFile> SaveAsync()
    {
        return Resolve<StoredFileManager>()
            .SaveAsync(new MemoryStream(Pdf), FileCategory.DoctorDocument, new StoredFileOwner());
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

    [Fact]
    public async Task A_Tenant_With_Its_Own_Database_Should_Still_Use_The_Host_Tables()
    {
        // Using this database would fail: it does not exist
        var tenantId = await InUnitOfWorkAsync(() => Resolve<IRepository<Tenant>>().InsertAndGetIdAsync(
            new Tenant("owndatabase", "Own database")
            {
                ConnectionString = SimpleStringCipher.Instance.Encrypt(
                    @"Server=(localdb)\MSSQLLocalDB;Database=NabdaTests_None;Trusted_Connection=True;Connect Timeout=5")
            }));

        using (Resolve<IAbpSession>().Use(tenantId, 5))
        {
            var file = await InUnitOfWorkAsync(SaveAsync);
            var download = await Resolve<StoredFileManager>().OpenForDownloadAsync(file.Id, 5, tenantId);
            await download.Content.DisposeAsync();
        }
    }

    private sealed class AllowDoctorDocuments : IFileAccessPolicy
    {
        public FileCategory Category => FileCategory.DoctorDocument;

        public Task<bool> CanReadAsync(StoredFile file, long userId, int? tenantId) => Task.FromResult(true);
    }
}

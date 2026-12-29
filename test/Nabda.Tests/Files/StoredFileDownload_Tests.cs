using Abp.Domain.Repositories;
using Castle.MicroKernel.Registration;
using Microsoft.EntityFrameworkCore;
using Nabda.Auditing;
using Nabda.Files;
using NSubstitute;
using Shouldly;
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Files;

public class StoredFileDownload_Tests : FileStorage_TestBase
{
    private const long UserId = 5;

    [Fact]
    public async Task A_Category_Without_A_Policy_Should_Be_Closed()
    {
        var file = await SaveWithoutPolicyAsync(Pdf);
        AddPolicy(FileCategory.ProfileImage, allow: true); // Another category

        (await Manager.OpenForDownloadAsync(file.Id, UserId, null)).ShouldBeNull();
        (await LogCountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task The_Policy_Should_Decide()
    {
        var file = await SaveWithoutPolicyAsync(Pdf);
        AddPolicy(WithoutPolicy, allow: false);

        (await Manager.OpenForDownloadAsync(file.Id, UserId, null)).ShouldBeNull();
        (await LogCountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task Two_Policies_For_A_Category_Should_Close_It()
    {
        var file = await SaveWithoutPolicyAsync(Pdf);
        AddPolicy(WithoutPolicy, allow: true);
        AddPolicy(WithoutPolicy, allow: true);

        (await Manager.OpenForDownloadAsync(file.Id, UserId, null)).ShouldBeNull();
    }

    [Fact]
    public async Task An_Allowed_Download_Should_Be_Logged()
    {
        var file = await SaveWithoutPolicyAsync(Jpeg);
        AddPolicy(WithoutPolicy, allow: true);

        var download = await Manager.OpenForDownloadAsync(file.Id, UserId, 1);

        using (var content = new MemoryStream())
        using (download.Content)
        {
            await download.Content.CopyToAsync(content);
            content.ToArray().ShouldBe(Jpeg);
        }

        download.ContentType.ShouldBe("image/jpeg");
        download.FileName.ShouldBe($"file-{file.Id:N}.jpg");

        var log = await UsingDbContextAsync(context => context.SensitiveAccessLogs.SingleAsync());
        log.UserId.ShouldBe(UserId);
        log.TenantId.ShouldBe(1); // Of the user, not of the file
        log.EntityType.ShouldBe("StoredFile");
        log.EntityId.ShouldBe(file.Id.ToString());
        log.Action.ShouldBe("Download");
        log.CreationTime.ShouldNotBe(default);
    }

    [Fact]
    public async Task An_Exchanged_File_Should_Not_Be_Sent()
    {
        var file = await SaveWithoutPolicyAsync(Pdf);
        AddPolicy(WithoutPolicy, allow: true);
        await File.WriteAllBytesAsync(Path.Combine(Root, file.StoragePath), Jpeg);

        await Should.ThrowAsync<CryptographicException>(() => Manager.OpenForDownloadAsync(file.Id, UserId, null));
        (await LogCountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task Another_Tenants_File_Should_Be_Refused_Even_If_The_Policy_Allows()
    {
        var file = await SaveWithoutPolicyAsync(Pdf, tenantId: 2);
        AddPolicy(WithoutPolicy, allow: true);

        (await Manager.OpenForDownloadAsync(file.Id, UserId, 1)).ShouldBeNull();
        (await LogCountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task An_Unknown_File_Should_Return_Nothing()
    {
        AddPolicy(WithoutPolicy, allow: true);

        (await Manager.OpenForDownloadAsync(Guid.NewGuid(), UserId, null)).ShouldBeNull();
        (await LogCountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task Nothing_Should_Be_Returned_When_The_Log_Cannot_Be_Written()
    {
        var file = await SaveWithoutPolicyAsync(Pdf);
        AddPolicy(WithoutPolicy, allow: true);
        var log = Substitute.For<IRepository<SensitiveAccessLog, long>>();
        log.InsertAsync(Arg.Any<SensitiveAccessLog>())
            .Returns<Task<SensitiveAccessLog>>(_ => throw new InvalidOperationException("log is down"));
        LocalIocManager.IocContainer.Register(Component.For<IRepository<SensitiveAccessLog, long>>()
            .Instance(log)
            .Named(Guid.NewGuid().ToString())
            .IsDefault());

        await Should.ThrowAsync<Exception>(() => Manager.OpenForDownloadAsync(file.Id, UserId, null));

        (await LogCountAsync()).ShouldBe(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_Access_Log_Should_Be_Append_Only(bool delete)
    {
        await UsingDbContextAsync(context =>
        {
            context.SensitiveAccessLogs.Add(new SensitiveAccessLog
            {
                UserId = UserId,
                EntityType = "StoredFile",
                EntityId = "1",
                Action = SensitiveAccessLog.Download
            });
            return Task.CompletedTask;
        });

        void Change(EntityFrameworkCore.NabdaDbContext context)
        {
            var log = context.SensitiveAccessLogs.Single();
            if (delete)
            {
                context.Remove(log);
            }
            else
            {
                log.UserId++;
            }
        }

        await Should.ThrowAsync<InvalidOperationException>(() => UsingDbContextAsync(context =>
        {
            Change(context);
            return Task.CompletedTask;
        }));
        Should.Throw<InvalidOperationException>(() => UsingDbContext(Change));

        (await UsingDbContextAsync(context => context.SensitiveAccessLogs.SingleAsync())).UserId.ShouldBe(UserId);
    }

    [Theory]
    [InlineData("../outside")]
    [InlineData("ab/../../outside")]
    [InlineData("C:/Windows/win.ini")]
    [InlineData("/etc/passwd")]
    public async Task The_Store_Should_Not_Leave_Its_Folder(string path)
    {
        if (path.StartsWith("C:") && !OperatingSystem.IsWindows())
        {
            // Not a drive there, but an ordinary name inside the folder
            return;
        }

        var store = Resolve<IFileStore>();

        await Should.ThrowAsync<ArgumentException>(() => store.ReadAsync(path));
        Should.Throw<ArgumentException>(() => store.Delete(path));
    }

    [Fact]
    public void The_Store_Should_Work_In_A_Drive_Root()
    {
        var store = new LocalDiskFileStore(
            new FileStorageOptions(Path.GetPathRoot(Root)), Resolve<FileCipher>());

        // No such file: only the path check runs
        Should.NotThrow(() => store.Delete(store.GetPath(Guid.NewGuid())));
    }

    private Task<int> LogCountAsync()
    {
        return UsingDbContextAsync(context => context.SensitiveAccessLogs.CountAsync());
    }

    private void AddPolicy(FileCategory category, bool allow)
    {
        LocalIocManager.IocContainer.Register(Component.For<IFileAccessPolicy>()
            .Instance(new FixedPolicy(category, allow))
            .Named(Guid.NewGuid().ToString()));
    }

    private sealed class FixedPolicy : IFileAccessPolicy
    {
        private readonly bool _allow;

        public FileCategory Category { get; }

        public FixedPolicy(FileCategory category, bool allow)
        {
            Category = category;
            _allow = allow;
        }

        public Task<bool> CanReadAsync(StoredFile file, long userId, int? tenantId) => Task.FromResult(_allow);
    }
}

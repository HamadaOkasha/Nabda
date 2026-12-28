using Abp;
using Abp.Domain.Repositories;
using Nabda.Auditing;
using Nabda.Files;
using Nabda.MultiTenancy;
using Shouldly;
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Web.Host.Tests;

public class Files_Tests
{
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n%%EOF");

    // No policy of the application is for it
    private const FileCategory WithoutPolicy = (FileCategory)99;

    private static Task<StoredFile> SaveAsync(FilesTestHost host, FileCategory category, int? tenantId = null)
    {
        return host.InUnitOfWorkAsync(async ioc =>
        {
            var file = await ioc.Resolve<StoredFileManager>().SaveAsync(
                new MemoryStream(Pdf), FileCategory.PlatformReceipt, new StoredFileOwner { TenantId = tenantId });
            file.Category = category;

            return file;
        });
    }

    private static Task<int> LogCountAsync(FilesTestHost host)
    {
        return host.InUnitOfWorkAsync(ioc => ioc.Resolve<IRepository<SensitiveAccessLog, long>>().CountAsync());
    }

    private static async Task<string> DescribeAsync(HttpResponseMessage response)
    {
        var headers = response.Headers.Concat(response.Content.Headers)
            .OrderBy(h => h.Key)
            .Select(h => $"{h.Key}: {string.Join(",", h.Value)}");

        return $"{(int)response.StatusCode}\n{string.Join("\n", headers)}\n{await response.Content.ReadAsStringAsync()}";
    }

    [Fact]
    public async Task Should_Send_An_Allowed_File_As_A_Private_Attachment()
    {
        using var host = await FilesTestHost.StartAsync();
        var file = await SaveAsync(host, WithoutPolicy);
        host.AllowAll(WithoutPolicy);
        await host.SignInAsync(userId: 5);

        var response = await host.Client.GetAsync($"/api/files/{file.Id}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsByteArrayAsync()).ShouldBe(Pdf);
        response.Content.Headers.ContentType.ToString().ShouldBe("application/pdf");
        response.Content.Headers.ContentDisposition.DispositionType.ShouldBe("attachment");
        response.Content.Headers.ContentDisposition.FileName.ShouldBe($"file-{file.Id:N}.pdf");
        response.Headers.GetValues("X-Content-Type-Options").ShouldBe(new[] { "nosniff" });
        response.Headers.CacheControl.Private.ShouldBeTrue();
        response.Headers.CacheControl.NoStore.ShouldBeTrue();
        (await DescribeAsync(response)).ShouldNotContain(file.StoragePath);
        (await LogCountAsync(host)).ShouldBe(1);
    }

    [Fact]
    public async Task Denied_Unknown_And_Other_Clinic_Files_Should_Look_The_Same()
    {
        using var host = await FilesTestHost.StartAsync();
        var denied = await SaveAsync(host, FileCategory.PlatformReceipt);
        var otherClinic = await SaveAsync(host, WithoutPolicy, tenantId: 999);
        host.AllowAll(WithoutPolicy);
        var tenantId = await host.InUnitOfWorkAsync(ioc => ioc.Resolve<IRepository<Tenant>>()
            .InsertAndGetIdAsync(new Tenant("clinic", "Clinic")));
        await host.SignInAsync(userId: 5, tenantId);

        var unknown = await DescribeAsync(await host.Client.GetAsync($"/api/files/{Guid.NewGuid()}"));

        unknown.ShouldStartWith("404");
        unknown.ShouldNotContain("client"); // The client's index page must not answer instead
        (await DescribeAsync(await host.Client.GetAsync($"/api/files/{denied.Id}"))).ShouldBe(unknown);
        (await DescribeAsync(await host.Client.GetAsync($"/api/files/{otherClinic.Id}"))).ShouldBe(unknown);
        (await DescribeAsync(await host.Client.GetAsync("/api/files/not-an-id"))).ShouldStartWith("404");
        (await LogCountAsync(host)).ShouldBe(0);
    }

    [Fact]
    public async Task Should_Require_Sign_In()
    {
        using var host = await FilesTestHost.StartAsync();
        var file = await SaveAsync(host, WithoutPolicy);
        host.AllowAll(WithoutPolicy);

        var response = await host.Client.GetAsync($"/api/files/{file.Id}");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await LogCountAsync(host)).ShouldBe(0);
    }

    [Fact]
    public async Task A_Token_Without_An_Account_Should_Be_Refused()
    {
        using var host = await FilesTestHost.StartAsync();
        var file = await SaveAsync(host, FileCategory.DoctorDocument);
        host.AllowAll(FileCategory.DoctorDocument);
        host.SendToken(userId: 5);

        var response = await host.Client.GetAsync($"/api/files/{file.Id}");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("wwwroot")]
    [InlineData("wwwroot/uploads")]
    [InlineData("files")]
    public async Task Startup_Should_Refuse_A_Folder_Inside_The_Application(string storageRoot)
    {
        var exception = await Should.ThrowAsync<Exception>(() => FilesTestHost.StartAsync(storageRoot));

        exception.GetBaseException().ShouldBeOfType<AbpInitializationException>()
            .Message.ShouldContain("FileStorage:RootPath");
    }
}

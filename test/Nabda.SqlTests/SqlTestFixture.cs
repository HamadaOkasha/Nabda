using Abp;
using Abp.Dependency;
using Castle.MicroKernel.Registration;
using System;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

/// <summary>
/// Creates the database and starts the ABP modules once for all tests in the collection.
/// </summary>
public class SqlTestFixture : IAsyncLifetime
{
    private readonly SqlTestDatabase _database = new();
    private AbpBootstrapper _bootstrapper;

    public IIocManager IocManager => _bootstrapper.IocManager;

    public async Task InitializeAsync()
    {
        try
        {
            await _database.CreateAsync();
            await _database.CreateSampleTablesAsync();

            _bootstrapper = AbpBootstrapper.Create<NabdaSqlTestModule>(
                options => options.IocManager = new IocManager());

            _bootstrapper.IocManager.IocContainer.Register(
                Component.For<SqlTestDatabase>().Instance(_database));

            _bootstrapper.Initialize();
        }
        catch
        {
            // xunit does not call DisposeAsync when setup fails.
            await DisposeAsync();
            throw;
        }
    }

    public async Task DisposeAsync()
    {
        try
        {
            _bootstrapper?.Dispose();
            _bootstrapper = null;
        }
        finally
        {
            await _database.DropAsync();
        }
    }
}

[CollectionDefinition(Name)]
public class SqlTestCollection : ICollectionFixture<SqlTestFixture>
{
    public const string Name = "SQL Server";
}

using Abp;
using Abp.Dependency;
using Castle.MicroKernel.Registration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Nabda.EntityFrameworkCore;
using Nabda.Tests.Isolation;
using System;
using System.Threading.Tasks;
using Xunit;

// The login tests replace the global clock, so no test of this project may run next to another
[assembly: CollectionBehavior(DisableTestParallelization = true)]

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
            await CreateSampleTablesAsync();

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

    /// <summary>Creates the tables of the test-only entities, which have no migration.</summary>
    private async Task CreateSampleTablesAsync()
    {
        var withoutSamples = new DbContextOptionsBuilder<NabdaDbContext>();
        NabdaDbContextConfigurer.Configure(withoutSamples, _database.ConnectionString);

        var withSamples = new DbContextOptionsBuilder<NabdaDbContext>();
        NabdaDbContextConfigurer.Configure(withSamples, _database.ConnectionString);
        withSamples.ReplaceService<IModelCustomizer, SampleModelCustomizer>();

        await using var before = new NabdaDbContext(withoutSamples.Options);
        await using var after = new NabdaDbContext(withSamples.Options);

        var operations = after.GetService<IMigrationsModelDiffer>().GetDifferences(
            before.GetService<IDesignTimeModel>().Model.GetRelationalModel(),
            after.GetService<IDesignTimeModel>().Model.GetRelationalModel());

        foreach (var command in after.GetService<IMigrationsSqlGenerator>().Generate(operations))
        {
            await after.Database.ExecuteSqlRawAsync(command.CommandText);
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

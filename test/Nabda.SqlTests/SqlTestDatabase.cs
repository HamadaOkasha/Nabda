using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Nabda.EntityFrameworkCore;
using System;
using System.Threading.Tasks;

namespace Nabda.SqlTests;

/// <summary>
/// A throwaway database with a unique name. Only this database is ever created or dropped.
/// </summary>
public class SqlTestDatabase
{
    private const string ServerVariable = "NABDA_TEST_SQL";

    private const string DefaultServer =
        @"Server=(localdb)\MSSQLLocalDB;Trusted_Connection=True;TrustServerCertificate=True";

    private readonly string _name = "NabdaTests_" + Guid.NewGuid().ToString("N");
    private readonly string _serverConnectionString;

    public string ConnectionString { get; }

    public SqlTestDatabase()
    {
        var server = Environment.GetEnvironmentVariable(ServerVariable);
        var builder = new SqlConnectionStringBuilder(string.IsNullOrWhiteSpace(server) ? DefaultServer : server);

        builder.InitialCatalog = "master";
        _serverConnectionString = builder.ConnectionString;

        builder.InitialCatalog = _name;
        ConnectionString = builder.ConnectionString;
    }

    public async Task CreateAsync()
    {
        await ExecuteOnServerAsync($"CREATE DATABASE [{_name}]");
        await ExecuteOnServerAsync($"ALTER DATABASE [{_name}] SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE");

        var options = new DbContextOptionsBuilder<NabdaDbContext>();
        NabdaDbContextConfigurer.Configure(options, ConnectionString);

        await using var context = new NabdaDbContext(options.Options);
        await context.Database.MigrateAsync();
    }

    public async Task DropAsync()
    {
        SqlConnection.ClearAllPools();

        await ExecuteOnServerAsync(
            $"""
             IF DB_ID(N'{_name}') IS NOT NULL
             BEGIN
                 ALTER DATABASE [{_name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                 DROP DATABASE [{_name}];
             END
             """);
    }

    private async Task ExecuteOnServerAsync(string sql)
    {
        await using var connection = new SqlConnection(_serverConnectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand(sql, connection) { CommandTimeout = 120 };
        await command.ExecuteNonQueryAsync();
    }
}

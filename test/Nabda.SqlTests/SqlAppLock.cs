using Abp.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nabda.EntityFrameworkCore;
using System.Data;
using System.Threading.Tasks;

namespace Nabda.SqlTests;

/// <summary>What SQL Server knows about the application locks of the test database.</summary>
public static class SqlAppLock
{
    /// <summary>
    /// Number of application lock requests in this database that are waiting for another transaction.
    /// </summary>
    public static async Task<int> CountWaitingAsync(IDbContextProvider<NabdaDbContext> dbContextProvider)
    {
        await using var command = await CreateCommandAsync(
            dbContextProvider,
            "SELECT COUNT(*) FROM sys.dm_tran_locks " +
            "WHERE resource_database_id = DB_ID() AND resource_type = 'APPLICATION' AND request_status = 'WAIT'");

        return (int)await command.ExecuteScalarAsync();
    }

    private static async Task<SqlCommand> CreateCommandAsync(
        IDbContextProvider<NabdaDbContext> dbContextProvider, string text)
    {
        var context = await dbContextProvider.GetDbContextAsync();

        var command = (SqlCommand)context.Database.GetDbConnection().CreateCommand();
        command.Transaction = (SqlTransaction)context.Database.CurrentTransaction.GetDbTransaction();
        command.CommandText = text;

        return command;
    }
}

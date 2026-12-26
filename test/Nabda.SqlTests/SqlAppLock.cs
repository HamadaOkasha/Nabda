using Abp.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nabda.EntityFrameworkCore;
using System.Data;
using System.Threading.Tasks;

namespace Nabda.SqlTests;

/// <summary>
/// SQL application locks on the connection and transaction of the current unit of work.
/// For tests only: the production lock service is a separate task.
/// </summary>
public static class SqlAppLock
{
    public const int Granted = 0;
    public const int GrantedAfterWaiting = 1;
    public const int TimedOut = -1;

    /// <returns>The return value of sp_getapplock. Negative means the lock was not taken.</returns>
    public static async Task<int> AcquireAsync(
        IDbContextProvider<NabdaDbContext> dbContextProvider, string name, int timeoutMilliseconds = 5000)
    {
        await using var command = await CreateCommandAsync(dbContextProvider, "sp_getapplock");
        command.CommandType = CommandType.StoredProcedure;
        command.Parameters.AddWithValue("@Resource", name);
        command.Parameters.AddWithValue("@LockMode", "Exclusive");
        command.Parameters.AddWithValue("@LockOwner", "Transaction");
        command.Parameters.AddWithValue("@LockTimeout", timeoutMilliseconds);

        var result = command.Parameters.Add("@Result", SqlDbType.Int);
        result.Direction = ParameterDirection.ReturnValue;

        await command.ExecuteNonQueryAsync();

        return (int)result.Value;
    }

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

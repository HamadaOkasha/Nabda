using Abp;
using Abp.Dependency;
using Abp.Domain.Uow;
using Abp.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Nabda.EntityFrameworkCore;
using System;
using System.Data;
using System.Threading.Tasks;

namespace Nabda.Locking;

/// <summary>SQL Server application locks, owned by the transaction of the current unit of work.</summary>
public class SqlServerAppLock : IAppLock, ITransientDependency
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    private readonly IDbContextProvider<NabdaDbContext> _dbContextProvider;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public SqlServerAppLock(
        IDbContextProvider<NabdaDbContext> dbContextProvider,
        IUnitOfWorkManager unitOfWorkManager)
    {
        _dbContextProvider = dbContextProvider;
        _unitOfWorkManager = unitOfWorkManager;
    }

    public Task AcquireAsync(string name, TimeSpan? timeout = null)
    {
        return AcquireAsync(name, "Exclusive", timeout);
    }

    public Task AcquireSharedAsync(string name, TimeSpan? timeout = null)
    {
        return AcquireAsync(name, "Shared", timeout);
    }

    private async Task AcquireAsync(string name, string mode, TimeSpan? timeout)
    {
        // The rest of a name can be personal data, such as a phone number, so messages leave it out.
        var kind = name.Split(':')[0];
        var context = _unitOfWorkManager.Current == null ? null : await _dbContextProvider.GetDbContextAsync();
        var transaction = context?.Database.CurrentTransaction
            ?? throw new InvalidOperationException(
                $"The application lock '{kind}' needs an active transactional unit of work.");

        var wait = timeout ?? DefaultTimeout;

        await using var command = (SqlCommand)context.Database.GetDbConnection().CreateCommand();
        command.Transaction = (SqlTransaction)transaction.GetDbTransaction();
        command.CommandText = "sp_getapplock";
        command.CommandType = CommandType.StoredProcedure;
        command.CommandTimeout = (int)wait.TotalSeconds + 30;
        command.Parameters.AddWithValue("@Resource", name);
        command.Parameters.AddWithValue("@LockMode", mode);
        command.Parameters.AddWithValue("@LockOwner", "Transaction");
        command.Parameters.AddWithValue("@LockTimeout", (int)wait.TotalMilliseconds);

        var result = command.Parameters.Add("@Result", SqlDbType.Int);
        result.Direction = ParameterDirection.ReturnValue;

        await command.ExecuteNonQueryAsync();

        // Negative means the lock was not taken: -1 is a timeout, -3 a deadlock.
        var code = (int)result.Value;
        if (code == -1)
        {
            throw new TimeoutException($"Timed out after {wait.TotalSeconds}s waiting for the application lock '{kind}'.");
        }

        if (code == -3)
        {
            throw new AppLockDeadlockException($"Deadlock while waiting for the application lock '{kind}'.");
        }

        if (code < 0)
        {
            throw new AbpException($"Could not take the application lock '{kind}': sp_getapplock returned {code}.");
        }
    }
}

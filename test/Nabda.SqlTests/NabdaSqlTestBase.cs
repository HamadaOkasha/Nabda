using Abp.Dependency;
using Abp.Domain.Uow;
using Abp.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Nabda.EntityFrameworkCore;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Transactions;
using Xunit;

namespace Nabda.SqlTests;

[Collection(SqlTestCollection.Name)]
public abstract class NabdaSqlTestBase
{
    private static int _day;

    private readonly SqlTestFixture _fixture;

    protected NabdaSqlTestBase(SqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    protected IIocManager IocManager => _fixture.IocManager;

    /// <summary>
    /// A day of its own, later than those before, so that an alert raised by another test does not hold this
    /// one's back.
    /// </summary>
    protected static DateTime NextTestDay()
    {
        return new DateTime(2030, 1, 1, 12, 0, 0).AddDays(Interlocked.Increment(ref _day));
    }

    protected T Resolve<T>()
    {
        return _fixture.IocManager.Resolve<T>();
    }

    /// <summary>
    /// Runs the work in its own unit of work and transaction, even inside another one, then commits.
    /// </summary>
    protected async Task<T> InUnitOfWorkAsync<T>(Func<Task<T>> work)
    {
        using var unitOfWork = Resolve<IUnitOfWorkManager>().Begin(TransactionScopeOption.RequiresNew);

        var result = await work();
        await unitOfWork.CompleteAsync();

        return result;
    }

    protected Task InUnitOfWorkAsync(Func<Task> work)
    {
        return InUnitOfWorkAsync(async () =>
        {
            await work();
            return true;
        });
    }

    /// <summary>Starts all the calls together, each on its own thread.</summary>
    protected static async Task<T[]> ParallelAsync<T>(int count, Func<int, Task<T>> call)
    {
        var start = new TaskCompletionSource();
        var tasks = Enumerable.Range(0, count)
            .Select(i => Task.Run(async () =>
            {
                await start.Task;
                return await call(i);
            }))
            .ToList();
        start.SetResult();

        return await Task.WhenAll(tasks);
    }

    /// <returns>Every text column of the database, as Table.Column, in which some row holds the value.</returns>
    protected Task<List<string>> StringColumnsContainingAsync(string value)
    {
        return InUnitOfWorkAsync(async () =>
        {
            var context = await Resolve<IDbContextProvider<NabdaDbContext>>().GetDbContextAsync();
            var columns = await context.Database.SqlQueryRaw<string>(
                    "SELECT TABLE_NAME + '.' + COLUMN_NAME AS Value FROM INFORMATION_SCHEMA.COLUMNS " +
                    "WHERE DATA_TYPE IN ('char', 'nchar', 'varchar', 'nvarchar', 'text', 'ntext')")
                .ToListAsync();
            columns.ShouldContain("AbpAuditLogs.Parameters");

            var found = new List<string>();
            foreach (var column in columns)
            {
                var parts = column.Split('.');
#pragma warning disable EF1002 // The names come from the database itself.
                var count = await context.Database.SqlQueryRaw<int>(
                        $"SELECT COUNT(*) AS Value FROM [{parts[0]}] WHERE CHARINDEX({{0}}, [{parts[1]}]) > 0", value)
                    .ToListAsync();
#pragma warning restore EF1002
                if (count.Single() > 0)
                {
                    found.Add(column);
                }
            }

            return found;
        });
    }
}

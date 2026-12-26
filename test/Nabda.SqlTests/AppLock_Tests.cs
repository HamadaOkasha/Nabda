using Abp.EntityFrameworkCore;
using Nabda.EntityFrameworkCore;
using Shouldly;
using System;
using System.Collections.Concurrent;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

public class AppLock_Tests : NabdaSqlTestBase
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(30);

    private readonly IDbContextProvider<NabdaDbContext> _dbContextProvider;

    public AppLock_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
        _dbContextProvider = Resolve<IDbContextProvider<NabdaDbContext>>();
    }

    [Fact]
    public async Task Same_Lock_Name_Should_Run_One_After_The_Other()
    {
        var name = Guid.NewGuid().ToString();
        var events = new ConcurrentQueue<string>();
        var firstHasLock = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondResult = 0;

        var first = Task.Run(() => InUnitOfWorkAsync(async () =>
        {
            (await SqlAppLock.AcquireAsync(_dbContextProvider, name)).ShouldBe(SqlAppLock.Granted);
            events.Enqueue("first enters");
            firstHasLock.SetResult();

            // Keep the lock until SQL Server reports that the second request is blocked.
            while (await SqlAppLock.CountWaitingAsync(_dbContextProvider) == 0)
            {
                events.Count.ShouldBe(1, "the second unit of work was not blocked");
                await Task.Delay(20);
            }

            events.Enqueue("first leaves");
        }));

        // If the first one fails before taking the lock, report its error instead of waiting.
        await await Task.WhenAny(firstHasLock.Task, first).WaitAsync(Deadline);

        var second = Task.Run(() => InUnitOfWorkAsync(async () =>
        {
            secondResult = await SqlAppLock.AcquireAsync(_dbContextProvider, name);
            events.Enqueue("second enters");
        }));

        await Task.WhenAll(first, second).WaitAsync(Deadline);

        secondResult.ShouldBe(SqlAppLock.GrantedAfterWaiting);
        events.ShouldBe(new[] { "first enters", "first leaves", "second enters" });
    }

    [Fact]
    public async Task Different_Lock_Names_Should_Not_Block_Each_Other()
    {
        await InUnitOfWorkAsync(async () =>
        {
            (await SqlAppLock.AcquireAsync(_dbContextProvider, Guid.NewGuid().ToString()))
                .ShouldBe(SqlAppLock.Granted);

            // The first transaction is still open while the second one takes its lock.
            var other = await InUnitOfWorkAsync(
                () => SqlAppLock.AcquireAsync(_dbContextProvider, Guid.NewGuid().ToString()));

            other.ShouldBe(SqlAppLock.Granted);
        });
    }

    [Fact]
    public async Task Should_Return_Negative_Result_When_Lock_Is_Held()
    {
        var name = Guid.NewGuid().ToString();

        await InUnitOfWorkAsync(async () =>
        {
            (await SqlAppLock.AcquireAsync(_dbContextProvider, name)).ShouldBe(SqlAppLock.Granted);

            var other = await InUnitOfWorkAsync(
                () => SqlAppLock.AcquireAsync(_dbContextProvider, name, timeoutMilliseconds: 200));

            other.ShouldBe(SqlAppLock.TimedOut);
        });
    }
}

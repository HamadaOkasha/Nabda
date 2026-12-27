using Abp.Domain.Uow;
using Abp.EntityFrameworkCore;
using Nabda.EntityFrameworkCore;
using Nabda.Locking;
using Shouldly;
using System;
using System.Collections.Concurrent;
using System.Threading.Tasks;
using System.Transactions;
using Xunit;

namespace Nabda.SqlTests;

public class AppLock_Tests : NabdaSqlTestBase
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(30);

    private readonly IDbContextProvider<NabdaDbContext> _dbContextProvider;
    private readonly IAppLock _appLock;

    public AppLock_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
        _dbContextProvider = Resolve<IDbContextProvider<NabdaDbContext>>();
        _appLock = Resolve<IAppLock>();
    }

    [Fact]
    public async Task Same_Lock_Name_Should_Run_One_After_The_Other()
    {
        var name = Guid.NewGuid().ToString();
        var events = new ConcurrentQueue<string>();
        var firstHasLock = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var first = Task.Run(() => InUnitOfWorkAsync(async () =>
        {
            await _appLock.AcquireAsync(name);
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
            await _appLock.AcquireAsync(name);
            events.Enqueue("second enters");
        }));

        await Task.WhenAll(first, second).WaitAsync(Deadline);

        events.ShouldBe(new[] { "first enters", "first leaves", "second enters" });
    }

    [Fact]
    public async Task Different_Lock_Names_Should_Not_Block_Each_Other()
    {
        await InUnitOfWorkAsync(async () =>
        {
            await _appLock.AcquireAsync(Guid.NewGuid().ToString());

            // The first transaction is still open while the second one takes its lock.
            await InUnitOfWorkAsync(() => _appLock.AcquireAsync(Guid.NewGuid().ToString(), TimeSpan.FromSeconds(1)));
        });
    }

    [Fact]
    public async Task Should_Throw_When_The_Wait_Times_Out()
    {
        var rest = Guid.NewGuid().ToString();
        var name = "Kind:" + rest;

        await InUnitOfWorkAsync(async () =>
        {
            await _appLock.AcquireAsync(name);

            var exception = await Should.ThrowAsync<TimeoutException>(
                () => InUnitOfWorkAsync(() => _appLock.AcquireAsync(name, TimeSpan.FromMilliseconds(200))));

            exception.Message.ShouldContain("'Kind'");
            exception.Message.ShouldNotContain(rest);
        });
    }

    [Fact]
    public async Task Shared_Holders_Should_Run_Together()
    {
        var name = Guid.NewGuid().ToString();

        await InUnitOfWorkAsync(async () =>
        {
            await _appLock.AcquireSharedAsync(name);

            // The first transaction is still open while the second one takes its lock.
            await InUnitOfWorkAsync(() => _appLock.AcquireSharedAsync(name, TimeSpan.FromSeconds(1)));
        });
    }

    [Theory]
    [InlineData(true)] // Shared keeps exclusive out
    [InlineData(false)] // And the reverse
    public async Task Shared_And_Exclusive_Should_Block_Each_Other(bool sharedFirst)
    {
        var name = Guid.NewGuid().ToString();
        Task Take(bool shared) => shared
            ? _appLock.AcquireSharedAsync(name, TimeSpan.FromMilliseconds(200))
            : _appLock.AcquireAsync(name, TimeSpan.FromMilliseconds(200));

        await InUnitOfWorkAsync(async () =>
        {
            await Take(sharedFirst);

            await Should.ThrowAsync<TimeoutException>(() => InUnitOfWorkAsync(() => Take(!sharedFirst)));
        });

        // The lock goes with its transaction
        await InUnitOfWorkAsync(() => Take(!sharedFirst));
    }

    [Fact]
    public async Task Should_Require_A_Transaction()
    {
        await Should.ThrowAsync<InvalidOperationException>(() => _appLock.AcquireAsync("no unit of work"));

        using var unitOfWork = Resolve<IUnitOfWorkManager>().Begin(new UnitOfWorkOptions
        {
            Scope = TransactionScopeOption.RequiresNew,
            IsTransactional = false
        });

        await Should.ThrowAsync<InvalidOperationException>(() => _appLock.AcquireAsync("no transaction"));
    }
}

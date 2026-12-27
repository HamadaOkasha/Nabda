using Abp.Dependency;
using Abp.Domain.Uow;
using System;
using System.Threading.Tasks;
using System.Transactions;
using Xunit;

namespace Nabda.SqlTests;

[Collection(SqlTestCollection.Name)]
public abstract class NabdaSqlTestBase
{
    private readonly SqlTestFixture _fixture;

    protected NabdaSqlTestBase(SqlTestFixture fixture)
    {
        _fixture = fixture;
    }

    protected IIocManager IocManager => _fixture.IocManager;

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
}

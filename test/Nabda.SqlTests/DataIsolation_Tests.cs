using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Nabda.EntityFrameworkCore;
using Nabda.MultiTenancy;
using Nabda.Tests.Isolation;
using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

public class DataIsolation_Tests : NabdaSqlTestBase
{
    public DataIsolation_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
    }

    [Fact]
    public async Task Unit_Of_Work_Should_Run_At_Read_Committed()
    {
        const int readCommitted = 2; // sys.dm_exec_sessions

        var level = await InUnitOfWorkAsync(async () =>
        {
            var context = await ContextAsync();

            return await context.Database
                .SqlQueryRaw<short>("SELECT transaction_isolation_level AS Value FROM sys.dm_exec_sessions WHERE session_id = @@SPID")
                .SingleAsync();
        });

        level.ShouldBe((short)readCommitted);
    }

    [Fact]
    public async Task Clinic_Should_See_Only_Its_Own_Data_And_No_Tenant_Should_See_None()
    {
        var first = await CreateTenantAsync();
        var second = await CreateTenantAsync();
        await InsertAsync(first, "first");
        await InsertAsync(second, "second");

        (await NotesAsync(first)).ShouldBe("first");
        (await NotesAsync(second)).ShouldBe("second");
        (await NotesAsync(null)).ShouldBe("");
    }

    [Fact]
    public async Task Entity_Attached_With_A_Made_Up_Tenant_Should_Change_Nothing()
    {
        var mine = await CreateTenantAsync();
        var other = await CreateTenantAsync();
        var foreignId = await InsertAsync(other, "theirs");

        await Should.ThrowAsync<Exception>(() => InTenantAsync(mine, context =>
        {
            context.Update(new SampleAppointment { Id = foreignId, TenantId = mine, Note = "stolen" });
            return Task.FromResult(true);
        }));

        (await NotesAsync(other)).ShouldBe("theirs");
        (await NotesAsync(mine)).ShouldBe("");
    }

    // The database is shared by the whole collection, so every test uses its own tenants
    private Task<int> CreateTenantAsync()
    {
        var name = "t" + Guid.NewGuid().ToString("N");

        return InUnitOfWorkAsync(() => Resolve<IRepository<Tenant>>().InsertAndGetIdAsync(new Tenant(name, name)));
    }

    private async Task<long> InsertAsync(int tenantId, string note)
    {
        var appointment = new SampleAppointment { TenantId = tenantId, Note = note };

        await InTenantAsync(tenantId, context =>
        {
            context.Add(appointment);
            return Task.FromResult(true);
        });

        return appointment.Id;
    }

    private Task<string> NotesAsync(int? tenantId)
    {
        return InTenantAsync(tenantId, async context =>
            string.Join(",", await context.Set<SampleAppointment>().Select(a => a.Note).ToListAsync()));
    }

    private Task<T> InTenantAsync<T>(int? tenantId, Func<NabdaDbContext, Task<T>> work)
    {
        return InUnitOfWorkAsync(async () =>
        {
            var unitOfWork = Resolve<IUnitOfWorkManager>().Current;

            using (unitOfWork.SetTenantId(tenantId))
            {
                var result = await work(await ContextAsync());
                await unitOfWork.SaveChangesAsync();
                return result;
            }
        });
    }

    private Task<NabdaDbContext> ContextAsync()
    {
        return Resolve<IDbContextProvider<NabdaDbContext>>().GetDbContextAsync();
    }
}

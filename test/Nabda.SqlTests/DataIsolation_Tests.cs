using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Nabda.Data;
using Nabda.EntityFrameworkCore;
using Nabda.MultiTenancy;
using Nabda.Tests.Isolation;
using Shouldly;
using System;
using System.Linq;
using System.Text.RegularExpressions;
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

    /// <summary>
    /// "@off = 1 OR TenantId = @tenant" cannot use an index, so that each query would read the rows of all clinics.
    /// </summary>
    [Fact]
    public async Task Clinic_Queries_Should_Compare_The_Tenant_Without_An_Or()
    {
        var tenantId = await CreateTenantAsync();

        var (clinicData, users) = await InTenantAsync(tenantId, context => Task.FromResult((
            context.Set<SampleAppointment>().ToQueryString(),
            context.Users.ToQueryString())));

        Regex.IsMatch(clinicData, @"(WHERE|AND) \[s\]\.\[TenantId\] = @").ShouldBeTrue(clinicData);
        clinicData.ShouldContain("[s].[IsDeleted] = CAST(0 AS bit)");
        Regex.IsMatch(users, @"(WHERE|AND) \[a\]\.\[TenantId\] = @").ShouldBeTrue(users);
    }

    /// <summary>The state of a filter is part of the compiled query, so one state must never answer for another.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_Same_Query_Should_Follow_Each_Change_Of_Filter_And_Tenant(bool reversed)
    {
        var first = await CreateTenantAsync();
        var second = await CreateTenantAsync();
        await InsertAsync(first, "first");
        await InsertAsync(second, "second");
        var deleted = await InsertAsync(first, "deleted");
        await InTenantAsync(first, async context =>
        {
            context.Remove(await context.Set<SampleAppointment>().SingleAsync(a => a.Id == deleted));
            return true;
        });

        // A shape of its own for each order, so that both start with a query that was never compiled
        async Task<string> NotesOfBothAsync(int? tenantId, params string[] disabledFilters)
        {
            return await InTenantAsync(tenantId, async context =>
            {
                using (Resolve<IUnitOfWorkManager>().Current.DisableFilter(disabledFilters))
                {
                    var rows = context.Set<SampleAppointment>().Where(a => a.TenantId == first || a.TenantId == second);
                    rows = reversed ? rows.OrderByDescending(a => a.Id) : rows.OrderBy(a => a.Id);
                    return string.Join(",", (await rows.Select(a => a.Note).ToListAsync()).Order());
                }
            });
        }

        var steps = new (int? Tenant, string[] Off, string Expected)[]
        {
            (first, [], "first"),
            (second, [], "second"),
            (null, [], ""),
            // The clinic's own filter still holds when only the one of ABP is off
            (first, [AbpDataFilters.MustHaveTenant], "first"),
            (first, [AbpDataFilters.MustHaveTenant, NabdaDataFilters.ClinicData], "first,second"),
            (first, [AbpDataFilters.MayHaveTenant], "first"),
            (first, [AbpDataFilters.SoftDelete], "deleted,first"),
            (first, [], "first")
        };

        foreach (var (tenant, off, expected) in reversed ? steps.Reverse() : steps)
        {
            (await NotesOfBothAsync(tenant, off)).ShouldBe(expected, $"{tenant}: {string.Join(",", off)}");
        }
    }

    [Fact]
    public async Task Without_A_Tenant_Only_Host_Users_Should_Be_Found()
    {
        var tenants = await InTenantAsync(null, context => context.Users.Select(u => u.TenantId).Distinct().ToListAsync());

        tenants.ShouldAllBe(t => t == null);
    }

    [Fact]
    public async Task Parallel_Clinics_Should_Never_Mix()
    {
        var tenants = new[] { await CreateTenantAsync(), await CreateTenantAsync() };
        await InsertAsync(tenants[0], "0");
        await InsertAsync(tenants[1], "1");

        var notes = await ParallelAsync(20, i => InTenantAsync(tenants[i % 2], async context =>
            string.Join(",", await context.Set<SampleAppointment>().Where(a => a.Note != "x")
                .Select(a => a.Note + context.Set<SampleAppointment>().Count()).ToListAsync())));

        for (var i = 0; i < notes.Length; i++)
        {
            notes[i].ShouldBe($"{i % 2}1");
        }
    }

    [Fact]
    public async Task Bulk_Changes_Should_Stay_In_The_Clinic()
    {
        var mine = await CreateTenantAsync();
        var other = await CreateTenantAsync();
        await InsertAsync(mine, "mine");
        await InsertAsync(other, "theirs");

        await InTenantAsync(mine, context =>
            context.Set<SampleAppointment>().ExecuteUpdateAsync(a => a.SetProperty(x => x.Note, "changed")));

        (await NotesAsync(mine)).ShouldBe("changed");
        (await NotesAsync(other)).ShouldBe("theirs");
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

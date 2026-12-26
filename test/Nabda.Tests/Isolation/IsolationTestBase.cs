using Abp.Domain.Uow;
using Abp.EntityFrameworkCore;
using Castle.MicroKernel.Registration;
using Microsoft.EntityFrameworkCore;
using Nabda.Data;
using Nabda.EntityFrameworkCore;
using Nabda.MultiTenancy;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Tests.Isolation;

/// <summary>
/// Two unpaid doctors (10, 11), two clinics (tenants 1 and 2) with one branch and one appointment each.
/// </summary>
public abstract class IsolationTestBase : NabdaTestBase
{
    private readonly FakeDoctor _doctor = new();

    protected IsolationTestBase()
    {
        LocalIocManager.IocContainer.Register(
            Component.For<ICurrentDoctor>().Instance(_doctor).IsDefault());

        // Tenant 1 is the seeded default tenant. ABP needs the tenant row to open a context for it.
        UsingDbContext(null, context => { context.Tenants.Add(new Tenant("Second", "Second")); });

        Seed(null, 10, new SampleBranch { OwnerDoctorId = 10, Name = "unpaid-10" });
        Seed(null, 11, new SampleBranch { OwnerDoctorId = 11, Name = "unpaid-11" });
        Seed(1, null, new SampleBranch { OwnerDoctorId = 12, TenantId = 1, Name = "tenant-1" });
        Seed(2, null, new SampleBranch { OwnerDoctorId = 13, TenantId = 2, Name = "tenant-2" });
        Seed(1, null, new SampleAppointment { TenantId = 1, Note = "a1" });
        Seed(2, null, new SampleAppointment { TenantId = 2, Note = "a2" });
    }

    /// <summary>Runs the work as this tenant and doctor, in one unit of work that saves at the end.</summary>
    protected async Task<T> ActAsAsync<T>(int? tenantId, int? doctorId, Func<IActiveUnitOfWork, NabdaDbContext, Task<T>> work)
    {
        AbpSession.TenantId = tenantId;
        _doctor.DoctorId = doctorId;

        var unitOfWorkManager = Resolve<IUnitOfWorkManager>();
        using var unitOfWork = unitOfWorkManager.Begin();
        var context = await Resolve<IDbContextProvider<NabdaDbContext>>().GetDbContextAsync();

        var result = await work(unitOfWorkManager.Current, context);
        await unitOfWork.CompleteAsync();

        return result;
    }

    protected Task ActAsAsync(int? tenantId, int? doctorId, Func<IActiveUnitOfWork, NabdaDbContext, Task> work)
    {
        return ActAsAsync(tenantId, doctorId, async (unitOfWork, context) =>
        {
            await work(unitOfWork, context);
            return true;
        });
    }

    protected static async Task<string> BranchNamesAsync(NabdaDbContext context)
    {
        return string.Join(",", await context.Set<SampleBranch>().Select(b => b.Name).OrderBy(n => n).ToListAsync());
    }

    protected static async Task<string> NotesAsync(NabdaDbContext context)
    {
        return string.Join(",", await context.Set<SampleAppointment>().Select(a => a.Note).OrderBy(n => n).ToListAsync());
    }

    /// <summary>All rows as stored, whoever they belong to: "tenant/owner/name" and "tenant/note".</summary>
    protected Task<string> StoredRowsAsync()
    {
        return ActAsAsync(null, null, async (_, context) =>
        {
            var branches = await context.Set<SampleBranch>().IgnoreQueryFilters()
                .Where(b => !b.IsDeleted).OrderBy(b => b.Id).ToListAsync();
            var appointments = await context.Set<SampleAppointment>().IgnoreQueryFilters()
                .Where(a => !a.IsDeleted).OrderBy(a => a.Id).ToListAsync();

            return string.Join(" ",
                branches.Select(b => $"{b.TenantId}/{b.OwnerDoctorId}/{b.Name}")
                    .Concat(appointments.Select(a => $"{a.TenantId}/{a.Note}")));
        });
    }

    private void Seed(int? tenantId, int? doctorId, object entity)
    {
        _doctor.DoctorId = doctorId;
        UsingDbContext(tenantId, context => { context.Add(entity); });
        _doctor.DoctorId = null;
    }

    private class FakeDoctor : ICurrentDoctor
    {
        public int? DoctorId { get; set; }
    }
}

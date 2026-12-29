using Abp;
using Abp.Domain.Uow;
using Microsoft.EntityFrameworkCore;
using Nabda.Data;
using Nabda.EntityFrameworkCore;
using Nabda.Tests.Architecture;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Isolation;

/// <summary>
/// Every entity of the application with a filtered data type, so that a new one is covered without changing this file:
/// only its owner reads and writes its rows.
/// </summary>
public class EveryEntityIsolation_Tests : IsolationTestBase
{
    // The row's tenant and owner doctor; clinic data has no owner doctor
    private const int ClinicTenant = 1;
    private const int ClinicDoctor = 12;
    private const int UnpaidDoctor = 10;

    private static readonly (string Name, int? TenantId, int? DoctorId)[] Strangers =
    {
        ("another clinic", 2, null),
        ("another unpaid doctor", null, 11),
        // The filters see no difference between these two: who they are is checked by DoctorAccess
        ("a patient", null, null),
        ("platform staff", null, null)
    };

    public static IEnumerable<object[]> Rows()
    {
        foreach (var type in NabdaCode.Classes)
        {
            if (typeof(IClinicData).IsAssignableFrom(type))
            {
                yield return new object[] { type, ClinicTenant };
            }
            else if (typeof(IHasOwnerDoctor).IsAssignableFrom(type))
            {
                yield return new object[] { type, ClinicTenant };
                yield return new object[] { type, null };
            }
        }
    }

    [Fact]
    public void Should_Cover_Both_Data_Types()
    {
        var types = Rows().Select(r => (Type)r[0]).ToList();

        types.ShouldContain(typeof(Nabda.Branches.Branch));
        types.ShouldContain(typeof(Nabda.Scheduling.DoctorSettings));
    }

    [Theory]
    [MemberData(nameof(Rows))]
    public Task Rows_Should_Be_Read_And_Written_Only_By_Their_Owner(Type type, int? tenantId)
    {
        var method = GetType().GetMethod(nameof(CheckAsync), BindingFlags.Instance | BindingFlags.NonPublic);

        return (Task)method.MakeGenericMethod(type).Invoke(this, new object[] { tenantId });
    }

    private async Task CheckAsync<TEntity>(int? tenantId)
        where TEntity : class
    {
        var owned = typeof(IHasOwnerDoctor).IsAssignableFrom(typeof(TEntity));
        var ownerDoctorId = tenantId == null ? UnpaidDoctor : ClinicDoctor;
        // A paid doctor signs in as a user of the clinic, an unpaid one by the doctor ID
        var ownerSession = tenantId == null ? (int?)ownerDoctorId : null;

        await ActAsAsync(tenantId, ownerSession, (_, context) => AddAsync(context, NewRow<TEntity>(context, tenantId, ownerDoctorId, 1)));
        var stored = await StoredAsync<TEntity>();
        (await CountAsync<TEntity>(tenantId, ownerSession)).ShouldBe(1, "the owner should see the row");

        // What can only be added is refused before anyone asks who the owner is
        var refusal = typeof(IAppendOnly).IsAssignableFrom(typeof(TEntity))
            ? typeof(InvalidOperationException)
            : typeof(AbpException);

        foreach (var (name, strangerTenant, strangerDoctor) in Strangers)
        {
            (await CountAsync<TEntity>(strangerTenant, strangerDoctor)).ShouldBe(0, $"{name} read the row");

            await Should.ThrowAsync<AbpException>(
                () => ActAsAsync(strangerTenant, strangerDoctor,
                    (_, context) => AddAsync(context, NewRow<TEntity>(context, tenantId, ownerDoctorId, 2))),
                $"{name} inserted a row as the owner");

            (await Should.ThrowAsync<Exception>(
                () => ActAsAsync(strangerTenant, strangerDoctor, async (_, context) =>
                {
                    var row = await context.Set<TEntity>().IgnoreQueryFilters().SingleAsync();
                    context.Entry(row).State = EntityState.Modified;
                }),
                $"{name} updated the row")).ShouldBeAssignableTo(refusal);

            (await Should.ThrowAsync<Exception>(
                () => ActAsAsync(strangerTenant, strangerDoctor, async (_, context) =>
                {
                    context.Remove(await context.Set<TEntity>().IgnoreQueryFilters().SingleAsync());
                }),
                $"{name} deleted the row")).ShouldBeAssignableTo(refusal);
        }

        (await StoredAsync<TEntity>()).ShouldBe(stored);
        owned.ShouldBe(!typeof(IClinicData).IsAssignableFrom(typeof(TEntity)));
    }

    private Task<int> CountAsync<TEntity>(int? tenantId, int? doctorId)
        where TEntity : class
    {
        return ActAsAsync(tenantId, doctorId, (_, context) => context.Set<TEntity>().CountAsync());
    }

    /// <summary>All stored values of all rows.</summary>
    private Task<string> StoredAsync<TEntity>()
        where TEntity : class
    {
        return ActAsAsync(null, null, async (_, context) =>
        {
            var rows = await context.Set<TEntity>().IgnoreQueryFilters().AsNoTracking().ToListAsync();
            var properties = context.Model.FindEntityType(typeof(TEntity)).GetProperties().ToList();

            return string.Join(";", rows.Select(row =>
                string.Join(",", properties.Select(p => $"{p.Name}={p.PropertyInfo?.GetValue(row)}"))));
        });
    }

    private static Task AddAsync(NabdaDbContext context, object row)
    {
        context.Add(row);
        return Task.CompletedTask;
    }

    /// <summary>A row with the required values filled in. The in-memory database checks no foreign keys.</summary>
    private static TEntity NewRow<TEntity>(NabdaDbContext context, int? tenantId, int ownerDoctorId, int number)
        where TEntity : class
    {
        var row = Activator.CreateInstance<TEntity>();
        var entityType = context.Model.FindEntityType(typeof(TEntity));

        foreach (var property in typeof(TEntity).GetProperties().Where(p => p.CanWrite))
        {
            if (property.PropertyType == typeof(string))
            {
                property.SetValue(row, "1");
            }
            else if (property.PropertyType == typeof(byte[]) && property.Name != "RowVersion")
            {
                property.SetValue(row, new byte[] { 1 });
            }
            else if (property.PropertyType == typeof(int) && property.Name.EndsWith("Id") && property.Name != "Id")
            {
                property.SetValue(row, 1);
            }
        }

        var key = entityType.FindPrimaryKey().Properties.Single();
        if (key.ValueGenerated == Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never)
        {
            key.PropertyInfo.SetValue(row, Convert.ChangeType(number, key.ClrType));
        }

        typeof(TEntity).GetProperty(nameof(IClinicData.TenantId)).SetValue(row, tenantId);
        (row as IHasOwnerDoctor)?.GetType().GetProperty(nameof(IHasOwnerDoctor.OwnerDoctorId)).SetValue(row, ownerDoctorId);

        return row;
    }
}

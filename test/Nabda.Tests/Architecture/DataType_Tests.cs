using Abp.Domain.Entities;
using Abp.EntityFrameworkCore;
using Abp.Domain.Uow;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Nabda.Authorization.Roles;
using Nabda.Authorization.Users;
using Nabda.Data;
using Nabda.EntityFrameworkCore;
using Nabda.MultiTenancy;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Architecture;

/// <summary>
/// Every entity declares who sees its rows (docs/Database_Design.md, section 1), and isolated ones have the filter.
/// </summary>
public class DataType_Tests : NabdaTestBase
{
    // Derived from ABP's entities, which bring their own tenant interfaces and filters
    private static readonly Type[] AbpEntities = { typeof(Tenant), typeof(Role), typeof(User) };

    [Fact]
    public async Task Every_Entity_Should_Declare_Its_Data_Type_And_Be_Filtered()
    {
        using var unitOfWork = Resolve<IUnitOfWorkManager>().Begin();
        var model = (await Resolve<IDbContextProvider<NabdaDbContext>>().GetDbContextAsync()).Model;

        // Also entities that are in the model without implementing ABP's interface
        var entities = NabdaCode.Classes.Where(IsEntity)
            .Union(model.GetEntityTypes().Select(t => t.ClrType).Where(NabdaCode.Classes.Contains))
            .Except(AbpEntities)
            .ToList();

        entities.ShouldNotBeEmpty();
        Violations(entities, model).ShouldBeEmpty();
    }

    [Fact]
    public void Should_Report_Entities_With_A_Wrong_Data_Type_Or_Without_The_Filter()
    {
        var modelBuilder = new ModelBuilder();
        // A filter of its own, not ours, as a configuration that replaces ours would leave it
        modelBuilder.Entity<Unfiltered>().HasQueryFilter(e => e.Id > 0);

        var violations = Violations(
            new[]
            {
                typeof(DirectMustHaveTenant), typeof(DirectMayHaveTenant), typeof(Undeclared), typeof(TwoTypes),
                typeof(Unfiltered), typeof(Platform)
            },
            modelBuilder.Model);

        violations.ShouldBe(new[]
        {
            "DirectMustHaveTenant uses IMustHaveTenant directly",
            "DirectMustHaveTenant must be exactly one of IClinicData, IHasOwnerDoctor and [PlatformData]",
            "DirectMayHaveTenant uses IMayHaveTenant directly",
            "DirectMayHaveTenant must be exactly one of IClinicData, IHasOwnerDoctor and [PlatformData]",
            "Undeclared must be exactly one of IClinicData, IHasOwnerDoctor and [PlatformData]",
            "TwoTypes must be exactly one of IClinicData, IHasOwnerDoctor and [PlatformData]",
            "TwoTypes has no isolation filter",
            "Unfiltered has no isolation filter"
        });
    }

    private static bool IsEntity(Type type)
    {
        return type.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEntity<>));
    }

    private static List<string> Violations(IEnumerable<Type> entities, IReadOnlyModel model)
    {
        var violations = new List<string>();

        foreach (var type in entities)
        {
            var clinic = typeof(IClinicData).IsAssignableFrom(type);
            var owned = typeof(IHasOwnerDoctor).IsAssignableFrom(type);
            var platform = type.IsDefined(typeof(PlatformDataAttribute));

            if (!clinic && typeof(IMustHaveTenant).IsAssignableFrom(type))
            {
                violations.Add($"{type.Name} uses IMustHaveTenant directly");
            }

            if (!owned && typeof(IMayHaveTenant).IsAssignableFrom(type))
            {
                violations.Add($"{type.Name} uses IMayHaveTenant directly");
            }

            if (new[] { clinic, owned, platform }.Count(x => x) != 1)
            {
                violations.Add($"{type.Name} must be exactly one of IClinicData, IHasOwnerDoctor and [PlatformData]");
            }

            var filter = model.FindEntityType(type)?.GetRootType().GetQueryFilter()?.ToString() ?? "";
            if (clinic && !filter.Contains(nameof(NabdaDbContext.IsClinicDataFilterEnabled))
                || owned && !filter.Contains(nameof(NabdaDbContext.IsOwnerDoctorFilterEnabled)))
            {
                violations.Add($"{type.Name} has no isolation filter");
            }
        }

        return violations;
    }

    private class DirectMustHaveTenant : Entity, IMustHaveTenant
    {
        public int TenantId { get; set; }
    }

    private class DirectMayHaveTenant : Entity, IMayHaveTenant
    {
        public int? TenantId { get; set; }
    }

    private class Undeclared : Entity
    {
    }

    [PlatformData]
    private class TwoTypes : Entity, IClinicData
    {
        public int TenantId { get; set; }
    }

    private class Unfiltered : Entity, IClinicData
    {
        public int TenantId { get; set; }
    }

    [PlatformData]
    private class Platform : Entity
    {
    }
}

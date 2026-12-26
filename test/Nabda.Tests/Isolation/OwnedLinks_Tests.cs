using Abp.Domain.Uow;
using Abp.EntityFrameworkCore;
using Nabda.Data;
using Nabda.EntityFrameworkCore;
using Shouldly;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Isolation;

public class OwnedLinks_Tests : NabdaTestBase
{
    /// <summary>
    /// A link between owned tables is a foreign key that includes OwnerDoctorId, so that no row refers to another
    /// doctor's row. Nabda.SqlTests shows SQL Server refusing it.
    /// </summary>
    [Fact]
    public async Task Links_Between_Owned_Tables_Should_Be_Foreign_Keys_With_The_Owner()
    {
        using var unitOfWork = Resolve<IUnitOfWorkManager>().Begin();
        var model = (await Resolve<IDbContextProvider<NabdaDbContext>>().GetDbContextAsync()).Model;
        var owned = model.GetEntityTypes()
            .Where(t => typeof(IHasOwnerDoctor).IsAssignableFrom(t.ClrType) && t.ClrType.Assembly == typeof(NabdaCoreModule).Assembly)
            .ToList();
        owned.ShouldNotBeEmpty();

        // Named after an owned entity, such as BranchId, but not a foreign key to it
        var unlinked =
            from type in owned
            from parent in owned
            let property = type.FindProperty(parent.ClrType.Name + "Id")
            where property != null && !property.GetContainingForeignKeys().Any(k => k.PrincipalEntityType == parent)
            select $"{type.ClrType.Name}.{property.Name}";

        var withoutOwner =
            from type in owned
            from key in type.GetForeignKeys()
            where owned.Contains(key.PrincipalEntityType)
                  && !key.Properties.Any(p => p.Name == nameof(IHasOwnerDoctor.OwnerDoctorId))
            select $"{type.ClrType.Name} -> {key.PrincipalEntityType.ClrType.Name}";

        unlinked.Concat(withoutOwner).ShouldBeEmpty();
    }
}

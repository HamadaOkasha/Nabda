using Abp.Domain.Repositories;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Users;
using Nabda.MultiTenancy;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.SqlTests;

/// <summary>
/// Users and clinics for the login tests, and a clock the test controls. The tests of the collection
/// run one after the other, so replacing the global clock is safe.
/// </summary>
public abstract class LoginSqlTestBase : NabdaSqlTestBase, IDisposable
{
    protected static readonly TimeSpan Deadline = TimeSpan.FromSeconds(30);

    private readonly IClockProvider _originalClock;

    protected TestClock Time { get; } = new();

    protected LoginSqlTestBase(SqlTestFixture fixture)
        : base(fixture)
    {
        _originalClock = Clock.Provider;
        Clock.Provider = Time;
    }

    public void Dispose()
    {
        Clock.Provider = _originalClock;
    }

    protected Task<int> CreateTenantAsync()
    {
        var name = "t" + Guid.NewGuid().ToString("N");

        return InUnitOfWorkAsync(() => Resolve<IRepository<Tenant>>().InsertAndGetIdAsync(new Tenant(name, name)));
    }

    protected Task<User> CreateUserAsync(int? tenantId)
    {
        var name = "u" + Guid.NewGuid().ToString("N");
        var user = new User
        {
            TenantId = tenantId,
            UserType = tenantId == null ? UserType.PlatformStaff : UserType.Doctor,
            UserName = name,
            Name = name,
            Surname = name,
            EmailAddress = name + "@example.com",
            Password = "not-a-real-hash",
            IsActive = true,
            SecurityStamp = Guid.NewGuid().ToString()
        };
        user.SetNormalizedNames();

        return InUnitOfWorkAsync(async () =>
        {
            await Resolve<IRepository<User, long>>().InsertAndGetIdAsync(user);
            return user;
        });
    }

    protected Task ChangeUserAsync(User user, Action<User> change)
    {
        return InUnitOfWorkAsync(async () =>
        {
            using (Resolve<Abp.Domain.Uow.IUnitOfWorkManager>().Current.SetTenantId(user.TenantId))
            {
                change(await Resolve<IRepository<User, long>>().GetAsync(user.Id));
                await Resolve<Abp.Domain.Uow.IUnitOfWorkManager>().Current.SaveChangesAsync();
            }
        });
    }

    protected Task DeactivateTenantAsync(int tenantId)
    {
        return InUnitOfWorkAsync(async () => (await Resolve<IRepository<Tenant>>().GetAsync(tenantId)).IsActive = false);
    }

    protected Task<List<T>> ReadAllAsync<T>(Func<IQueryable<T>, IQueryable<T>> query)
        where T : class, Abp.Domain.Entities.IEntity<long>
    {
        return InUnitOfWorkAsync(async () =>
            await query(await Resolve<IRepository<T, long>>().GetAllAsync()).AsNoTracking().ToListAsync());
    }
}

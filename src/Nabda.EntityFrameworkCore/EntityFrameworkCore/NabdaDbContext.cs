using Abp.Zero.EntityFrameworkCore;
using Nabda.Authorization.Roles;
using Nabda.Authorization.Users;
using Nabda.MultiTenancy;
using Microsoft.EntityFrameworkCore;

namespace Nabda.EntityFrameworkCore;

public partial class NabdaDbContext : AbpZeroDbContext<Tenant, Role, User, NabdaDbContext>
{
    /* Define a DbSet for each entity of the application */

    public NabdaDbContext(DbContextOptions<NabdaDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        ConfigureDataIsolation(modelBuilder);
    }
}

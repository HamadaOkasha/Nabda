using Abp.Zero.EntityFrameworkCore;
using Nabda.Authorization.Roles;
using Nabda.Authorization.Users;
using Nabda.Geography;
using Nabda.MultiTenancy;
using Nabda.Specialties;
using Microsoft.EntityFrameworkCore;

namespace Nabda.EntityFrameworkCore;

public class NabdaDbContext : AbpZeroDbContext<Tenant, Role, User, NabdaDbContext>
{
    /* Define a DbSet for each entity of the application */
    public DbSet<GeoUnit> GeoUnits { get; set; }
    public DbSet<Specialty> Specialties { get; set; }

    public NabdaDbContext(DbContextOptions<NabdaDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(NabdaDbContext).Assembly);
    }
}

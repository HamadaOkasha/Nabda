using Abp.Zero.EntityFrameworkCore;
using Nabda.Auditing;
using Nabda.Authorization.Roles;
using Nabda.Authorization.Users;
using Nabda.Files;
using Nabda.MultiTenancy;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Nabda.EntityFrameworkCore;

public class NabdaDbContext : AbpZeroDbContext<Tenant, Role, User, NabdaDbContext>
{
    /* Define a DbSet for each entity of the application */

    public DbSet<StoredFile> StoredFiles { get; set; }

    public DbSet<SensitiveAccessLog> SensitiveAccessLogs { get; set; }

    public NabdaDbContext(DbContextOptions<NabdaDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(NabdaDbContext).Assembly);
    }

    public override int SaveChanges()
    {
        CheckAppendOnly();
        return base.SaveChanges();
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        CheckAppendOnly();
        return base.SaveChangesAsync(cancellationToken);
    }

    private void CheckAppendOnly()
    {
        if (ChangeTracker.Entries<SensitiveAccessLog>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
        {
            throw new InvalidOperationException("Sensitive access logs cannot be updated or deleted.");
        }
    }
}

using Abp.Zero.EntityFrameworkCore;
using Nabda.Authorization.Login;
using Nabda.Authorization.Roles;
using Nabda.Authorization.Users;
using Nabda.MultiTenancy;
using Microsoft.EntityFrameworkCore;

namespace Nabda.EntityFrameworkCore;

public partial class NabdaDbContext : AbpZeroDbContext<Tenant, Role, User, NabdaDbContext>
{
    /* Define a DbSet for each entity of the application */

    public DbSet<RefreshToken> RefreshTokens { get; set; }

    public DbSet<LoginTicket> LoginTickets { get; set; }

    public NabdaDbContext(DbContextOptions<NabdaDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfiguration(new UserConfiguration());
        modelBuilder.ApplyConfiguration(new RefreshTokenConfiguration());
        modelBuilder.ApplyConfiguration(new LoginTicketConfiguration());

        ConfigureDataIsolation(modelBuilder);
    }
}

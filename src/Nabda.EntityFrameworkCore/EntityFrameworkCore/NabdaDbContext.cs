using Abp.Zero.EntityFrameworkCore;
using Nabda.Authorization.Roles;
using Nabda.Authorization.Users;
using Nabda.EntityFrameworkCore.Configurations;
using Nabda.MultiTenancy;
using Nabda.Notifications;
using Nabda.Otp;
using Nabda.Outbox;
using Microsoft.EntityFrameworkCore;

namespace Nabda.EntityFrameworkCore;

public class NabdaDbContext : AbpZeroDbContext<Tenant, Role, User, NabdaDbContext>
{
    /* Define a DbSet for each entity of the application */

    public DbSet<OutboxMessage> OutboxMessages { get; set; }

    public DbSet<NotificationTemplate> NotificationTemplates { get; set; }

    public DbSet<NotificationLog> NotificationLogs { get; set; }

    public DbSet<OtpCode> OtpCodes { get; set; }

    public NabdaDbContext(DbContextOptions<NabdaDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfiguration(new OutboxMessageConfiguration());
        modelBuilder.ApplyConfiguration(new NotificationTemplateConfiguration());
        modelBuilder.ApplyConfiguration(new NotificationLogConfiguration());
        modelBuilder.ApplyConfiguration(new OtpCodeConfiguration());
    }
}

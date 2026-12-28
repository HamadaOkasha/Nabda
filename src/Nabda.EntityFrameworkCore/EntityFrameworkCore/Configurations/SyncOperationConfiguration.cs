using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Authorization.Users;
using Nabda.Bookings;
using Nabda.MultiTenancy;
using Nabda.Offline;

namespace Nabda.EntityFrameworkCore.Configurations;

public class SyncOperationConfiguration : IEntityTypeConfiguration<SyncOperation>
{
    public void Configure(EntityTypeBuilder<SyncOperation> builder)
    {
        builder.HasOne<Tenant>().WithMany().HasForeignKey(o => o.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(o => o.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasAlternateKey(o => new { o.Id, o.TenantId });
        builder.HasOne<RegisteredDevice>().WithMany()
            .HasForeignKey(o => new { o.DeviceId, o.TenantId })
            .HasPrincipalKey(d => new { d.Id, d.TenantId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Appointment>().WithMany()
            .HasForeignKey(o => new { o.AppointmentId, o.TenantId })
            .HasPrincipalKey(a => new { a.Id, a.TenantId })
            .OnDelete(DeleteBehavior.Restrict);

        // What makes an operation that is sent twice count once
        builder.HasIndex(o => new { o.TenantId, o.ClientOperationId }).IsUnique()
            .HasDatabaseName(OfflineIndexes.Operation);
    }
}

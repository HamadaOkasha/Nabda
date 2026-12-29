using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Authorization.Users;
using Nabda.Bookings;
using Nabda.MultiTenancy;
using Nabda.Offline;

namespace Nabda.EntityFrameworkCore.Configurations;

public class SyncConflictConfiguration : IEntityTypeConfiguration<SyncConflict>
{
    public void Configure(EntityTypeBuilder<SyncConflict> builder)
    {
        builder.HasOne<Tenant>().WithMany().HasForeignKey(c => c.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(c => c.ResolvedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SyncOperation>().WithMany()
            .HasForeignKey(c => new { c.SyncOperationId, c.TenantId })
            .HasPrincipalKey(o => new { o.Id, o.TenantId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Appointment>().WithMany()
            .HasForeignKey(c => new { c.AppointmentId, c.TenantId })
            .HasPrincipalKey(a => new { a.Id, a.TenantId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(c => c.SyncOperationId).IsUnique();
        builder.HasIndex(c => new { c.TenantId, c.Status });

        builder.ToTable(t => t.HasCheckConstraint(
            "CK_SyncConflicts_Resolved",
            $"[Status] = {(int)SyncConflictStatus.Open} AND [ResolvedAt] IS NULL AND [PayloadJson] IS NOT NULL OR " +
            $"[Status] <> {(int)SyncConflictStatus.Open} AND [ResolvedAt] IS NOT NULL"));
    }
}

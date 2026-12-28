using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.MultiTenancy;
using Nabda.Queue;

namespace Nabda.EntityFrameworkCore.Configurations;

public class QueueStatusHistoryConfiguration : IEntityTypeConfiguration<QueueStatusHistory>
{
    public void Configure(EntityTypeBuilder<QueueStatusHistory> builder)
    {
        builder.HasOne<Tenant>().WithMany().HasForeignKey(h => h.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<QueueEntry>().WithMany()
            .HasForeignKey(h => new { h.QueueEntryId, h.TenantId })
            .HasPrincipalKey(e => new { e.Id, e.TenantId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Auditing;

namespace Nabda.EntityFrameworkCore.Configurations;

public class SensitiveAccessLogConfiguration : IEntityTypeConfiguration<SensitiveAccessLog>
{
    public void Configure(EntityTypeBuilder<SensitiveAccessLog> builder)
    {
        builder.ToTable("SensitiveAccessLogs");
        builder.HasIndex(l => new { l.EntityType, l.EntityId });
    }
}

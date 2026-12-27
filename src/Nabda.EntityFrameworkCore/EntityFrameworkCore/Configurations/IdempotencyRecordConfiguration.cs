using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Bookings;

namespace Nabda.EntityFrameworkCore.Configurations;

public class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.Property(r => r.Scope).IsUnicode(false);
        builder.HasIndex(r => new { r.Scope, r.Key }).IsUnique().HasDatabaseName(BookingIndexes.IdempotencyKey);
    }
}

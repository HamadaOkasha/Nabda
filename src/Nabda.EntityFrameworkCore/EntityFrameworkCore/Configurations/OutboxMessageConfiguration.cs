using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Outbox;

namespace Nabda.EntityFrameworkCore.Configurations;

public class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.Property(m => m.EventType).IsRequired().HasMaxLength(OutboxMessage.MaxEventTypeLength);
        builder.Property(m => m.PayloadJson).IsRequired();
        builder.Property(m => m.LastError).HasMaxLength(OutboxMessage.MaxLastErrorLength);

        builder.HasIndex(m => m.NextAttemptAt).HasFilter("[ProcessedAt] IS NULL AND [FailedAt] IS NULL");
    }
}

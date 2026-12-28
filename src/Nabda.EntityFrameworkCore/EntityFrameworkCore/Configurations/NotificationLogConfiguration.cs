using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Notifications;

namespace Nabda.EntityFrameworkCore.Configurations;

public class NotificationLogConfiguration : IEntityTypeConfiguration<NotificationLog>
{
    public void Configure(EntityTypeBuilder<NotificationLog> builder)
    {
        builder.Property(l => l.Provider).IsRequired().HasMaxLength(NotificationLog.MaxProviderLength);
        builder.Property(l => l.MaskedPhone).IsRequired().HasMaxLength(NotificationLog.MaxMaskedRecipientLength);
        builder.Property(l => l.ProviderMessageId).HasMaxLength(NotificationLog.MaxProviderMessageIdLength);
        builder.Property(l => l.Cost).HasPrecision(10, 4);
        builder.Property(l => l.AttemptId).IsConcurrencyToken();

        builder.HasIndex(l => new { l.TenantId, l.CreationTime });

        // Filtered to rows with a message, so sends without the outbox are not limited.
        builder.HasIndex(l => new { l.OutboxMessageId, l.Channel }).IsUnique();
    }
}

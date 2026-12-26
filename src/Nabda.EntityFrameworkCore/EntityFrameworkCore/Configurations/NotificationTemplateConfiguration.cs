using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Notifications;

namespace Nabda.EntityFrameworkCore.Configurations;

public class NotificationTemplateConfiguration : IEntityTypeConfiguration<NotificationTemplate>
{
    public void Configure(EntityTypeBuilder<NotificationTemplate> builder)
    {
        builder.Property(t => t.EventType).IsRequired().HasMaxLength(NotificationTemplate.MaxEventTypeLength);
        builder.Property(t => t.Language).IsRequired().HasMaxLength(NotificationTemplate.MaxLanguageLength);
        builder.Property(t => t.Subject).HasMaxLength(NotificationTemplate.MaxSubjectLength);
        builder.Property(t => t.Body).IsRequired().HasMaxLength(NotificationTemplate.MaxBodyLength);

        builder.HasIndex(t => new { t.EventType, t.Channel, t.Language }).IsUnique();
    }
}

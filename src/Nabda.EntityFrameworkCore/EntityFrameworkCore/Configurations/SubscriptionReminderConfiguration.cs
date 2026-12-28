using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Subscriptions;

namespace Nabda.EntityFrameworkCore.Configurations;

public class SubscriptionReminderConfiguration : IEntityTypeConfiguration<SubscriptionReminder>
{
    public void Configure(EntityTypeBuilder<SubscriptionReminder> builder)
    {
        builder.HasOne<Subscription>().WithMany().HasForeignKey(r => r.SubscriptionId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(r => new { r.SubscriptionId, r.PeriodEnd, r.Threshold }).IsUnique();
    }
}

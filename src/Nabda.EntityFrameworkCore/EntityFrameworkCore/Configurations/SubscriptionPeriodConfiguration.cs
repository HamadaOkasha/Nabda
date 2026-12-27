using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Subscriptions;

namespace Nabda.EntityFrameworkCore.Configurations;

public class SubscriptionPeriodConfiguration : IEntityTypeConfiguration<SubscriptionPeriod>
{
    public void Configure(EntityTypeBuilder<SubscriptionPeriod> builder)
    {
        builder.HasOne<Subscription>().WithMany().HasForeignKey(p => p.SubscriptionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SubscriptionPlan>().WithMany().HasForeignKey(p => p.PlanId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PlatformPayment>().WithMany().HasForeignKey(p => p.PaymentId).OnDelete(DeleteBehavior.Restrict);

        // A payment extends the time once
        builder.HasIndex(p => p.PaymentId).IsUnique();
        builder.ToTable(t => t.HasCheckConstraint("CK_SubscriptionPeriods_Dates", "[EndDate] >= [StartDate]"));
    }
}

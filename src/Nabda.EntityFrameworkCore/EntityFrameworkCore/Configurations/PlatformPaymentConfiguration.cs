using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Doctors;
using Nabda.Subscriptions;

namespace Nabda.EntityFrameworkCore.Configurations;

public class PlatformPaymentConfiguration : IEntityTypeConfiguration<PlatformPayment>
{
    public void Configure(EntityTypeBuilder<PlatformPayment> builder)
    {
        builder.Property(p => p.Amount).HasPrecision(18, 2);
        builder.Property(p => p.ExpectedAmount).HasPrecision(18, 2);

        builder.HasOne<Doctor>().WithMany().HasForeignKey(p => p.DoctorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SubscriptionPlan>().WithMany().HasForeignKey(p => p.PlanId).OnDelete(DeleteBehavior.Restrict);

        // Whatever the method: one transfer is easily recorded once as InstaPay and once as a bank transfer
        builder.HasIndex(p => p.ReferenceNumber).IsUnique().HasFilter("[ReferenceNumber] IS NOT NULL");
        builder.ToTable(t => t.HasCheckConstraint("CK_PlatformPayments_Amount", "[Amount] >= 0 AND [Months] BETWEEN 1 AND 12"));
    }
}

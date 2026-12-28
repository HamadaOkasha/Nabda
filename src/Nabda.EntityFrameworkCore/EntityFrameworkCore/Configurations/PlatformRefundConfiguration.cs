using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Subscriptions;

namespace Nabda.EntityFrameworkCore.Configurations;

public class PlatformRefundConfiguration : IEntityTypeConfiguration<PlatformRefund>
{
    public void Configure(EntityTypeBuilder<PlatformRefund> builder)
    {
        builder.Property(r => r.Amount).HasPrecision(18, 2);
        builder.HasOne<PlatformPayment>().WithMany().HasForeignKey(r => r.PlatformPaymentId).OnDelete(DeleteBehavior.Restrict);

        // The last defence against giving money back twice
        builder.HasIndex(r => r.PlatformPaymentId).IsUnique();
        builder.HasIndex(r => r.ReferenceNumber).IsUnique().HasFilter("[ReferenceNumber] IS NOT NULL");
        builder.ToTable(t => t.HasCheckConstraint("CK_PlatformRefunds_Amount", "[Amount] > 0"));
    }
}

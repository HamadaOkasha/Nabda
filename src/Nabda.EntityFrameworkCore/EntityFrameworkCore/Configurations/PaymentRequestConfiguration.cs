using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Doctors;
using Nabda.Files;
using Nabda.Subscriptions;

namespace Nabda.EntityFrameworkCore.Configurations;

public class PaymentRequestConfiguration : IEntityTypeConfiguration<PaymentRequest>
{
    public void Configure(EntityTypeBuilder<PaymentRequest> builder)
    {
        builder.Property(r => r.Amount).HasPrecision(18, 2);

        builder.HasOne<Doctor>().WithMany().HasForeignKey(r => r.DoctorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SubscriptionPlan>().WithMany().HasForeignKey(r => r.PlanId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(r => r.ReceiptFileId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PlatformPayment>().WithMany().HasForeignKey(r => r.PaymentId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(r => r.DoctorId, "IX_PaymentRequests_Pending").IsUnique().HasFilter("[Status] = 1");
        builder.HasIndex(r => new { r.DoctorId, r.Id });
        builder.HasIndex(r => r.PaymentId).IsUnique().HasFilter("[PaymentId] IS NOT NULL");
    }
}

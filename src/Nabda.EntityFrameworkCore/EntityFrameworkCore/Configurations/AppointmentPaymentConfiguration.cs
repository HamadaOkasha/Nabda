using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Bookings;
using Nabda.Files;
using Nabda.MultiTenancy;
using Nabda.Payments;

namespace Nabda.EntityFrameworkCore.Configurations;

public class AppointmentPaymentConfiguration : IEntityTypeConfiguration<AppointmentPayment>
{
    public void Configure(EntityTypeBuilder<AppointmentPayment> builder)
    {
        builder.Property(p => p.Amount).HasPrecision(10, 2);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(p => p.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasAlternateKey(p => new { p.Id, p.TenantId });
        builder.HasOne<Appointment>().WithMany()
            .HasForeignKey(p => new { p.AppointmentId, p.TenantId })
            .HasPrincipalKey(a => new { a.Id, a.TenantId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ClinicPaymentAccount>().WithMany()
            .HasForeignKey(p => new { p.PaymentAccountId, p.TenantId })
            .HasPrincipalKey(a => new { a.Id, a.TenantId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(p => p.ReceiptFileId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(p => new { p.TenantId, p.Method, p.ReferenceNumber })
            .IsUnique()
            .HasDatabaseName(AppointmentPaymentManager.ReferenceIndex)
            .HasFilter($"[ReferenceNumber] IS NOT NULL AND [Status] = {(int)AppointmentPaymentReview.Accepted}");
        builder.HasIndex(p => new { p.TenantId, p.Status, p.Id });
        builder.HasIndex(p => new { p.PaymentAccountId, p.TenantId, p.CreationTime })
            .IncludeProperties(p => new { p.Amount, p.Status });

        builder.ToTable(t => t.HasCheckConstraint("CK_AppointmentPayments_Amount", "[Amount] > 0"));
    }
}

public class AppointmentChargeConfiguration : IEntityTypeConfiguration<AppointmentCharge>
{
    public void Configure(EntityTypeBuilder<AppointmentCharge> builder)
    {
        builder.Property(c => c.Amount).HasPrecision(10, 2);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(c => c.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Appointment>().WithMany()
            .HasForeignKey(c => new { c.AppointmentId, c.TenantId })
            .HasPrincipalKey(a => new { a.Id, a.TenantId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_AppointmentCharges_Amount", "[Amount] > 0");
            t.HasCheckConstraint(
                "CK_AppointmentCharges_Void",
                "[VoidedAt] IS NULL AND [VoidedByUserId] IS NULL AND [VoidReason] IS NULL OR " +
                "[VoidedAt] IS NOT NULL AND [VoidReason] IS NOT NULL");
        });
    }
}

public class PaymentVerificationLogConfiguration : IEntityTypeConfiguration<PaymentVerificationLog>
{
    public void Configure(EntityTypeBuilder<PaymentVerificationLog> builder)
    {
        builder.HasOne<Tenant>().WithMany().HasForeignKey(l => l.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AppointmentPayment>().WithMany()
            .HasForeignKey(l => new { l.AppointmentPaymentId, l.TenantId })
            .HasPrincipalKey(p => new { p.Id, p.TenantId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class PaymentRefundConfiguration : IEntityTypeConfiguration<PaymentRefund>
{
    public void Configure(EntityTypeBuilder<PaymentRefund> builder)
    {
        builder.Property(r => r.Amount).HasPrecision(10, 2);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AppointmentPayment>().WithMany()
            .HasForeignKey(r => new { r.AppointmentPaymentId, r.TenantId })
            .HasPrincipalKey(p => new { p.Id, p.TenantId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.ToTable(t => t.HasCheckConstraint("CK_PaymentRefunds_Amount", "[Amount] > 0"));
    }
}

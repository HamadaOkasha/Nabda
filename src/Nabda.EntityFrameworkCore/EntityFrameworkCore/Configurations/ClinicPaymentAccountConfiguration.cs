using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.MultiTenancy;
using Nabda.Payments;

namespace Nabda.EntityFrameworkCore.Configurations;

public class ClinicPaymentAccountConfiguration : IEntityTypeConfiguration<ClinicPaymentAccount>
{
    public void Configure(EntityTypeBuilder<ClinicPaymentAccount> builder)
    {
        builder.HasOne<Tenant>().WithMany().HasForeignKey(a => a.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasAlternateKey(a => new { a.Id, a.TenantId });
        builder.HasIndex(a => a.TenantId);
        builder.Property(a => a.MonthlyLimit).HasPrecision(10, 2);

        builder.ToTable(t => t.HasCheckConstraint("CK_ClinicPaymentAccounts_MonthlyLimit", "[MonthlyLimit] > 0"));
    }
}

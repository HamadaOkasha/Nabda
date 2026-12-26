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
        builder.HasIndex(a => a.TenantId);
    }
}

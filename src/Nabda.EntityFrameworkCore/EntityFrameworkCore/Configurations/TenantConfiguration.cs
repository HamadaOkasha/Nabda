using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Doctors;
using Nabda.MultiTenancy;

namespace Nabda.EntityFrameworkCore.Configurations;

public class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        builder.HasOne<DoctorApplication>().WithMany().HasForeignKey(t => t.DoctorApplicationId)
            .OnDelete(DeleteBehavior.Restrict);

        // Also counting deleted clinics
        builder.HasIndex(t => t.DoctorApplicationId).IsUnique().HasFilter("[DoctorApplicationId] IS NOT NULL");
    }
}

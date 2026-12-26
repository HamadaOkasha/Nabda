using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Doctors;
using Nabda.MultiTenancy;
using Abp.Application.Editions;

namespace Nabda.EntityFrameworkCore.Configurations;

public class DoctorApplicationConfiguration : IEntityTypeConfiguration<DoctorApplication>
{
    public void Configure(EntityTypeBuilder<DoctorApplication> builder)
    {
        builder.HasOne<Doctor>().WithMany().HasForeignKey(a => a.DoctorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Edition>().WithMany().HasForeignKey(a => a.EditionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(a => a.TenantId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(a => a.DoctorId).IsUnique();
        builder.HasIndex(a => a.TenantId).IsUnique().HasFilter("[TenantId] IS NOT NULL");
    }
}

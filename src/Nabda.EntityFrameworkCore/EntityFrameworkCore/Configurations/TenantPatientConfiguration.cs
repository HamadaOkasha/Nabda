using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.MultiTenancy;
using Nabda.Patients;

namespace Nabda.EntityFrameworkCore.Configurations;

public class TenantPatientConfiguration : IEntityTypeConfiguration<TenantPatient>
{
    public void Configure(EntityTypeBuilder<TenantPatient> builder)
    {
        builder.HasOne<Tenant>().WithMany().HasForeignKey(p => p.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Patient>().WithMany().HasForeignKey(p => p.PatientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasAlternateKey(p => new { p.Id, p.TenantId });
        builder.HasIndex(p => new { p.TenantId, p.PatientId }).IsUnique();
        builder.HasIndex(p => new { p.TenantId, p.PatientNumber }).IsUnique();
    }
}

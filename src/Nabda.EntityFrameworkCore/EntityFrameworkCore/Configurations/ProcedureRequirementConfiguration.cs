using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Services;

namespace Nabda.EntityFrameworkCore.Configurations;

public class ProcedureRequirementConfiguration : IEntityTypeConfiguration<ProcedureRequirement>
{
    public void Configure(EntityTypeBuilder<ProcedureRequirement> builder)
    {
        builder.ConfigureOwned();
        builder.Property(r => r.Id).HasColumnName("ServiceId").ValueGeneratedNever();
        builder.HasOne<Service>().WithOne()
            .HasForeignKey<ProcedureRequirement>(r => new { r.Id, r.OwnerDoctorId })
            .HasPrincipalKey<Service>(s => new { s.Id, s.OwnerDoctorId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

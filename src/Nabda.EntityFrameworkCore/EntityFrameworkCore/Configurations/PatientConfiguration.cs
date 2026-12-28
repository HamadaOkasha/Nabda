using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Authorization.Users;
using Nabda.Patients;

namespace Nabda.EntityFrameworkCore.Configurations;

public class PatientConfiguration : IEntityTypeConfiguration<Patient>
{
    public void Configure(EntityTypeBuilder<Patient> builder)
    {
        builder.HasOne<User>().WithMany().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(p => p.Phone).IsUnicode(false);
        builder.HasIndex(p => new { p.Phone, p.NormalizedName });
    }
}

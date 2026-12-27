using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Authorization.Users;
using Nabda.Doctors;
using Nabda.Files;
using Nabda.MultiTenancy;
using Nabda.Specialties;

namespace Nabda.EntityFrameworkCore.Configurations;

public class DoctorConfiguration : IEntityTypeConfiguration<Doctor>
{
    public void Configure(EntityTypeBuilder<Doctor> builder)
    {
        builder.HasOne<User>().WithMany().HasForeignKey(d => d.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(d => d.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Specialty>().WithMany().HasForeignKey(d => d.SpecialtyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(d => d.ProfileImageId).OnDelete(DeleteBehavior.Restrict);

        // Deleted rows count too: an account, a clinic and a page link are never reused.
        builder.HasIndex(d => d.UserId).IsUnique();
        builder.HasIndex(d => d.TenantId).IsUnique().HasFilter("[TenantId] IS NOT NULL");
        builder.HasIndex(d => d.Slug).IsUnique();

        builder.HasIndex(d => d.LicenseNumber).IsUnique()
            .HasFilter("[LicenseNumber] IS NOT NULL AND [IsDeleted] = 0");
    }
}

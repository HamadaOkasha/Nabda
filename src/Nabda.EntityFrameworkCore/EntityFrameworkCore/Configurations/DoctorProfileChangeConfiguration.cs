using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Doctors;
using Nabda.Specialties;

namespace Nabda.EntityFrameworkCore.Configurations;

public class DoctorProfileChangeConfiguration : IEntityTypeConfiguration<DoctorProfileChange>
{
    public void Configure(EntityTypeBuilder<DoctorProfileChange> builder)
    {
        builder.HasOne<Doctor>().WithMany().HasForeignKey(c => c.DoctorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Specialty>().WithMany().HasForeignKey(c => c.NewSpecialtyId).OnDelete(DeleteBehavior.Restrict);

        // 1 is Pending.
        builder.HasIndex(c => c.DoctorId, "IX_DoctorProfileChanges_Pending").IsUnique()
            .HasFilter("[Status] = 1 AND [IsDeleted] = 0");
        builder.HasIndex(c => c.DoctorId, "IX_DoctorProfileChanges_DoctorId");
    }
}

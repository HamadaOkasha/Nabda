using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Doctors;
using Nabda.PublicPages;

namespace Nabda.EntityFrameworkCore.Configurations;

public class DoctorSlugConfiguration : IEntityTypeConfiguration<DoctorSlug>
{
    public void Configure(EntityTypeBuilder<DoctorSlug> builder)
    {
        builder.HasOne<Doctor>().WithMany().HasForeignKey(s => s.DoctorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(s => s.Slug).IsUnique();
    }
}

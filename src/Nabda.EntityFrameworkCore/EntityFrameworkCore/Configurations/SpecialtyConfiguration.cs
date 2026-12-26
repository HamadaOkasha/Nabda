using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Specialties;

namespace Nabda.EntityFrameworkCore.Configurations;

public class SpecialtyConfiguration : IEntityTypeConfiguration<Specialty>
{
    public void Configure(EntityTypeBuilder<Specialty> builder)
    {
        builder.HasIndex(s => s.NormalizedName).IsUnique().HasFilter("[IsDeleted] = 0");
        builder.HasIndex(s => s.NameEn).IsUnique().HasFilter("[IsDeleted] = 0");
    }
}

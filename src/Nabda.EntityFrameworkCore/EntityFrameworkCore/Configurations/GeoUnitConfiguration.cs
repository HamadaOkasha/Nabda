using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Geography;

namespace Nabda.EntityFrameworkCore.Configurations;

public class GeoUnitConfiguration : IEntityTypeConfiguration<GeoUnit>
{
    public void Configure(EntityTypeBuilder<GeoUnit> builder)
    {
        builder.HasOne(u => u.Parent).WithMany().HasForeignKey(u => u.ParentId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(u => new { u.ParentId, u.NormalizedName }).IsUnique().HasFilter("[IsDeleted] = 0");
        builder.HasIndex(u => new { u.ParentId, u.NameEn }).IsUnique().HasFilter("[IsDeleted] = 0");

        // Deleted rows count too: the importer never brings back a unit that an admin deleted.
        builder.HasIndex(u => u.Code).IsUnique().HasFilter("[Code] IS NOT NULL");
    }
}

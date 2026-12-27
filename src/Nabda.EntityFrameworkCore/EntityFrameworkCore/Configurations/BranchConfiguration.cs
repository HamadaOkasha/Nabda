using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Branches;
using Nabda.Geography;

namespace Nabda.EntityFrameworkCore.Configurations;

public class BranchConfiguration : IEntityTypeConfiguration<Branch>
{
    public void Configure(EntityTypeBuilder<Branch> builder)
    {
        builder.ConfigureOwned();
        builder.HasAlternateKey(b => new { b.Id, b.OwnerDoctorId });
        builder.HasOne<GeoUnit>().WithMany().HasForeignKey(b => b.GeoUnitId).OnDelete(DeleteBehavior.Restrict);

        builder.Property(b => b.Phone).IsUnicode(false);
        builder.Property(b => b.Latitude).HasPrecision(9, 6);
        builder.Property(b => b.Longitude).HasPrecision(9, 6);
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Doctors;
using Nabda.PublicPages;

namespace Nabda.EntityFrameworkCore.Configurations;

public class PageReportConfiguration : IEntityTypeConfiguration<PageReport>
{
    public void Configure(EntityTypeBuilder<PageReport> builder)
    {
        builder.HasOne<Doctor>().WithMany().HasForeignKey(r => r.DoctorId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(r => new { r.DoctorId, r.ClosedAt });
    }
}

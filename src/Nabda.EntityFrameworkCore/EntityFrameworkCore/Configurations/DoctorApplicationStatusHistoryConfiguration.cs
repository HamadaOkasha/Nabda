using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Doctors;

namespace Nabda.EntityFrameworkCore.Configurations;

public class DoctorApplicationStatusHistoryConfiguration : IEntityTypeConfiguration<DoctorApplicationStatusHistory>
{
    public void Configure(EntityTypeBuilder<DoctorApplicationStatusHistory> builder)
    {
        builder.HasOne<DoctorApplication>().WithMany().HasForeignKey(h => h.ApplicationId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

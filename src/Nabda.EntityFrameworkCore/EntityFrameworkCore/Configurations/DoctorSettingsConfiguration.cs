using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.MultiTenancy;
using Nabda.Scheduling;

namespace Nabda.EntityFrameworkCore.Configurations;

public class DoctorSettingsConfiguration : IEntityTypeConfiguration<DoctorSettings>
{
    public void Configure(EntityTypeBuilder<DoctorSettings> builder)
    {
        builder.HasOne<Tenant>().WithMany().HasForeignKey(s => s.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(s => s.TenantId).IsUnique().HasFilter("[IsDeleted] = 0");

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_DoctorSettings_CancellationDeadlineHours",
                "[CancellationDeadlineHours] BETWEEN 0 AND 48");
            t.HasCheckConstraint("CK_DoctorSettings_NotNegative",
                "[MinNoticeMinutes] >= 0 AND [MaxDaysAhead] >= 0 AND [LateAfterMinutes] >= 0");
        });
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Branches;
using Nabda.Scheduling;

namespace Nabda.EntityFrameworkCore.Configurations;

public class ScheduleExceptionConfiguration : IEntityTypeConfiguration<ScheduleException>
{
    public void Configure(EntityTypeBuilder<ScheduleException> builder)
    {
        builder.ConfigureOwned();
        // Not checked by SQL Server while the parent ID is null.
        builder.HasOne<Branch>().WithMany()
            .HasForeignKey(e => new { e.BranchId, e.OwnerDoctorId })
            .HasPrincipalKey(b => new { b.Id, b.OwnerDoctorId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ScheduleSession>().WithMany()
            .HasForeignKey(e => new { e.ScheduleSessionId, e.OwnerDoctorId })
            .HasPrincipalKey(s => new { s.Id, s.OwnerDoctorId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(e => e.StartTime).HasColumnType("time(0)");
        builder.Property(e => e.EndTime).HasColumnType("time(0)");

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_ScheduleExceptions_Dates", "[ToDate] >= [FromDate]");
            t.HasCheckConstraint("CK_ScheduleExceptions_Times",
                "([StartTime] IS NULL AND [EndTime] IS NULL) OR " +
                "([StartTime] IS NOT NULL AND [EndTime] IS NOT NULL AND [StartTime] <> [EndTime])");
        });
    }
}

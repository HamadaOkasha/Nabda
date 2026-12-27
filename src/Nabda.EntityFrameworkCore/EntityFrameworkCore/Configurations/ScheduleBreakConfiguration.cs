using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Scheduling;

namespace Nabda.EntityFrameworkCore.Configurations;

public class ScheduleBreakConfiguration : IEntityTypeConfiguration<ScheduleBreak>
{
    public void Configure(EntityTypeBuilder<ScheduleBreak> builder)
    {
        builder.ConfigureOwned();
        builder.HasOne<ScheduleSession>().WithMany(s => s.Breaks)
            .HasForeignKey(b => new { b.ScheduleSessionId, b.OwnerDoctorId })
            .HasPrincipalKey(s => new { s.Id, s.OwnerDoctorId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(b => b.StartTime).HasColumnType("time(0)");
        builder.Property(b => b.EndTime).HasColumnType("time(0)");
    }
}

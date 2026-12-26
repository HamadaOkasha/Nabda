using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Branches;
using Nabda.Scheduling;

namespace Nabda.EntityFrameworkCore.Configurations;

public class ScheduleSessionConfiguration : IEntityTypeConfiguration<ScheduleSession>
{
    public void Configure(EntityTypeBuilder<ScheduleSession> builder)
    {
        builder.ConfigureOwned();
        builder.HasAlternateKey(s => new { s.Id, s.OwnerDoctorId });
        builder.HasOne<Branch>().WithMany()
            .HasForeignKey(s => new { s.BranchId, s.OwnerDoctorId })
            .HasPrincipalKey(b => new { b.Id, b.OwnerDoctorId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(s => s.StartTime).HasColumnType("time(0)");
        builder.Property(s => s.EndTime).HasColumnType("time(0)");

        // What depends on the breaks is checked by ScheduleSession.GetError only.
        var (daily, duration) = ((int)ScheduleMode.DailyCapacity, (int)ScheduleMode.Duration);
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_ScheduleSessions_Times", "[StartTime] <> [EndTime]");
            t.HasCheckConstraint("CK_ScheduleSessions_ValidTo", "[ValidTo] IS NULL OR [ValidTo] >= [ValidFrom]");
            t.HasCheckConstraint("CK_ScheduleSessions_SlotMinutes",
                $"[Mode] = {daily} OR [SlotMinutes] BETWEEN {ScheduleSession.MinSlotMinutes} AND {ScheduleSession.MaxSlotMinutes}");
            t.HasCheckConstraint("CK_ScheduleSessions_Capacity",
                $"([Mode] = {duration} AND [Capacity] IS NULL) OR ([Mode] <> {duration} AND [Capacity] IS NOT NULL AND [Capacity] > 0)");
            t.HasCheckConstraint("CK_ScheduleSessions_ClinicReservedSlots",
                "[ClinicReservedSlots] >= 0 AND ([Capacity] IS NULL OR [ClinicReservedSlots] <= [Capacity])");
        });
    }
}

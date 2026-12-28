using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Bookings;
using Nabda.MultiTenancy;
using Nabda.Queue;

namespace Nabda.EntityFrameworkCore.Configurations;

public class QueueEntryConfiguration : IEntityTypeConfiguration<QueueEntry>
{
    public void Configure(EntityTypeBuilder<QueueEntry> builder)
    {
        builder.HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasAlternateKey(e => new { e.Id, e.TenantId });
        // The branch and session are those of the appointment, whose own keys check them
        builder.HasOne<Appointment>().WithMany()
            .HasForeignKey(e => new { e.AppointmentId, e.TenantId })
            .HasPrincipalKey(a => new { a.Id, a.TenantId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => e.AppointmentId).IsUnique();
        builder.HasIndex(e => new { e.TenantId, e.QueueDate, e.ScheduleSessionId, e.QueueNumber }).IsUnique();
        builder.HasIndex(e => new { e.TenantId, e.QueueDate, e.ScheduleSessionId, e.OfflineNumber }).IsUnique()
            .HasFilter("[OfflineNumber] IS NOT NULL");
        // A clinic is one doctor, who sees one patient at a time
        builder.HasIndex(e => e.TenantId).IsUnique()
            .HasDatabaseName("IX_QueueEntries_InConsultation")
            .HasFilter($"[Status] = {(int)QueueStatus.InConsultation}");

        builder.ToTable(t =>
            t.HasCheckConstraint("CK_QueueEntries_Urgent", "[IsUrgent] = 0 OR [UrgentReason] IS NOT NULL"));
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Absences;
using Nabda.Bookings;
using Nabda.Branches;
using Nabda.MultiTenancy;
using Nabda.Scheduling;

namespace Nabda.EntityFrameworkCore.Configurations;

// Every key holds the tenant, so a row cannot refer to an absence or appointment of another clinic
public class EmergencyClosureEventConfiguration : IEntityTypeConfiguration<EmergencyClosureEvent>
{
    public void Configure(EntityTypeBuilder<EmergencyClosureEvent> builder)
    {
        builder.ToTable(t => t.HasCheckConstraint("CK_EmergencyClosureEvents_Times", "[EndUtc] > [StartUtc]"));
        builder.HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasAlternateKey(e => new { e.Id, e.TenantId });
        builder.HasIndex(e => new { e.TenantId, e.EndUtc });
    }
}

public class EmergencyClosureTargetConfiguration : IEntityTypeConfiguration<EmergencyClosureTarget>
{
    public void Configure(EntityTypeBuilder<EmergencyClosureTarget> builder)
    {
        builder.ToTable(t => t.HasCheckConstraint("CK_EmergencyClosureTargets_One",
            "([BranchId] IS NULL AND [ScheduleSessionId] IS NOT NULL) OR ([BranchId] IS NOT NULL AND [ScheduleSessionId] IS NULL)"));
        builder.HasOne<EmergencyClosureEvent>().WithMany()
            .HasForeignKey(t => new { t.EventId, t.TenantId })
            .HasPrincipalKey(e => new { e.Id, e.TenantId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Branch>().WithMany().HasForeignKey(t => t.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ScheduleSession>().WithMany().HasForeignKey(t => t.ScheduleSessionId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class EmergencyClosureAppointmentConfiguration : IEntityTypeConfiguration<EmergencyClosureAppointment>
{
    public void Configure(EntityTypeBuilder<EmergencyClosureAppointment> builder)
    {
        builder.HasAlternateKey(r => new { r.Id, r.TenantId });
        builder.HasOne<EmergencyClosureEvent>().WithMany()
            .HasForeignKey(r => new { r.EventId, r.TenantId })
            .HasPrincipalKey(e => new { e.Id, e.TenantId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Appointment>().WithMany()
            .HasForeignKey(r => new { r.AppointmentId, r.TenantId })
            .HasPrincipalKey(a => new { a.Id, a.TenantId })
            .OnDelete(DeleteBehavior.Restrict);

        // One decision at a time. It can lose its new time to the same absence no second time, but to another one
        builder.HasIndex(r => r.AppointmentId).IsUnique().HasFilter("[Outcome] IS NULL")
            .HasDatabaseName("IX_EmergencyClosureAppointments_Open");
        builder.HasIndex(r => new { r.TenantId, r.EventId, r.Outcome });
    }
}

public class EmergencyRescheduleOfferConfiguration : IEntityTypeConfiguration<EmergencyRescheduleOffer>
{
    public void Configure(EntityTypeBuilder<EmergencyRescheduleOffer> builder)
    {
        builder.HasOne<EmergencyClosureAppointment>().WithMany()
            .HasForeignKey(o => new { o.ClosureAppointmentId, o.TenantId })
            .HasPrincipalKey(r => new { r.Id, r.TenantId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Bookings;
using Nabda.Branches;
using Nabda.Doctors;
using Nabda.MultiTenancy;
using Nabda.Scheduling;
using Nabda.Services;

namespace Nabda.EntityFrameworkCore.Configurations;

/*
 * The branch, service and session are foreign keys on (ID, doctor ID), like the links of the clinic setup, so that a
 * booking cannot refer to another doctor's setup. They cannot include TenantId: it is nullable in the setup tables,
 * which EF does not allow in a key. That the doctor is the tenant's is checked by BookingTransaction.
 * Links between clinic tables are on (ID, TenantId).
 */
internal static class BookingConfigurationExtensions
{
    /// <summary>What <see cref="Appointment"/> and <see cref="AppointmentHold"/> share.</summary>
    public static void ConfigureBookedSlot<TEntity>(this EntityTypeBuilder<TEntity> builder)
        where TEntity : BookedSlot
    {
        builder.HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Doctor>().WithMany().HasForeignKey(e => e.DoctorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Branch>().WithMany()
            .HasForeignKey(e => new { e.BranchId, e.DoctorId })
            .HasPrincipalKey(b => new { b.Id, b.OwnerDoctorId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Service>().WithMany()
            .HasForeignKey(e => new { e.ServiceId, e.DoctorId })
            .HasPrincipalKey(s => new { s.Id, s.OwnerDoctorId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ScheduleSession>().WithMany()
            .HasForeignKey(e => new { e.ScheduleSessionId, e.DoctorId })
            .HasPrincipalKey(s => new { s.Id, s.OwnerDoctorId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(e => e.StartTime).HasColumnType("time(0)");
        builder.Property(e => e.EndTime).HasColumnType("time(0)");
        builder.Property(e => e.Price).HasPrecision(10, 2);
        builder.Property(e => e.DepositDue).HasPrecision(10, 2);

        builder.HasIndex(e => new { e.TenantId, e.SessionDate, e.ScheduleSessionId });
    }

    /// <summary>All times of a booking, or none of them.</summary>
    public const string TimesConstraint =
        "([StartTime] IS NULL AND [EndTime] IS NULL AND [StartUtc] IS NULL AND [EndUtc] IS NULL AND [BlockedUntilUtc] IS NULL) OR " +
        "([StartTime] IS NOT NULL AND [EndTime] IS NOT NULL AND [StartUtc] IS NOT NULL AND [EndUtc] IS NOT NULL " +
        "AND [BlockedUntilUtc] IS NOT NULL AND [EndUtc] > [StartUtc] AND [BlockedUntilUtc] >= [EndUtc])";
}

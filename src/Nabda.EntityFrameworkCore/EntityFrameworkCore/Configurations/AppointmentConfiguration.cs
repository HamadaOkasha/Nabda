using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Bookings;
using Nabda.Patients;
using System.Linq;

namespace Nabda.EntityFrameworkCore.Configurations;

public class AppointmentConfiguration : IEntityTypeConfiguration<Appointment>
{
    public void Configure(EntityTypeBuilder<Appointment> builder)
    {
        builder.ConfigureBookedSlot();
        builder.HasAlternateKey(a => new { a.Id, a.TenantId });
        builder.HasOne<Appointment>().WithMany()
            .HasForeignKey(a => new { a.OriginalAppointmentId, a.TenantId })
            .HasPrincipalKey(a => new { a.Id, a.TenantId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<TenantPatient>().WithMany()
            .HasForeignKey(a => new { a.TenantPatientId, a.TenantId })
            .HasPrincipalKey(p => new { p.Id, p.TenantId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(a => a.Language).IsUnicode(false).HasDefaultValue("ar");
        builder.Property(a => a.Number).IsUnicode(false).IsRequired();
        builder.HasIndex(a => a.Number).IsUnique();
        builder.Property(a => a.ExtraCharges).HasPrecision(10, 2).HasDefaultValue(0m);

        // The last defence against double booking: equal starts only, overlaps are for the booking lock. A clinic is
        // one doctor.
        var takingTime = string.Join(", ", Appointment.TimeTakingStatuses.Select(s => (int)s));
        builder.HasIndex(a => new { a.TenantId, a.StartUtc })
            .IsUnique()
            .HasDatabaseName(BookingIndexes.AppointmentSlot)
            .HasFilter($"[StartUtc] IS NOT NULL AND [IsDeleted] = 0 AND [Status] IN ({takingTime})");
        builder.HasIndex(a => new { a.TenantId, a.LocalDate, a.Status });
        // For the reminders of all clinics
        builder.HasIndex(a => a.LocalDate)
            .HasFilter($"[Status] = {(int)AppointmentStatus.Confirmed} AND [RemindedAt] IS NULL AND [IsDeleted] = 0");

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Appointments_Times", BookingConfigurationExtensions.TimesConstraint);
            t.HasCheckConstraint("CK_Appointments_Price", "[Price] >= 0");
            t.HasCheckConstraint("CK_Appointments_ExtraCharges", "[ExtraCharges] >= 0");
            t.HasCheckConstraint(
                "CK_Appointments_Original",
                $"[Type] = {(int)AppointmentType.Regular} AND [OriginalAppointmentId] IS NULL OR " +
                $"[Type] = {(int)AppointmentType.FollowUp} AND [OriginalAppointmentId] IS NOT NULL");
        });
    }
}

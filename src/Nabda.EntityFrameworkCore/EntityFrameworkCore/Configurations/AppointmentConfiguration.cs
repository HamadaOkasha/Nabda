using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Bookings;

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

        builder.Property(a => a.Number).IsUnicode(false).IsRequired();
        builder.HasIndex(a => a.Number).IsUnique();

        // The last defence against double booking: equal starts only, overlaps are for the booking lock. The statuses
        // are Pending, Confirmed and Completed; the others give the time back. A clinic is one doctor.
        builder.HasIndex(a => new { a.TenantId, a.StartUtc })
            .IsUnique()
            .HasDatabaseName(BookingIndexes.AppointmentSlot)
            .HasFilter("[StartUtc] IS NOT NULL AND [IsDeleted] = 0 AND [Status] IN " +
                       $"({(int)AppointmentStatus.Pending}, {(int)AppointmentStatus.Confirmed}, {(int)AppointmentStatus.Completed})");
        builder.HasIndex(a => new { a.TenantId, a.LocalDate, a.Status });

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Appointments_Times", BookingConfigurationExtensions.TimesConstraint);
            t.HasCheckConstraint("CK_Appointments_Price", "[Price] >= 0");
        });
    }
}

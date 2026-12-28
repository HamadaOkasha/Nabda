using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Bookings;

namespace Nabda.EntityFrameworkCore.Configurations;

public class AppointmentHoldConfiguration : IEntityTypeConfiguration<AppointmentHold>
{
    public void Configure(EntityTypeBuilder<AppointmentHold> builder)
    {
        builder.ConfigureBookedSlot();
        builder.HasOne<Appointment>().WithMany()
            .HasForeignKey(h => new { h.AppointmentId, h.TenantId })
            .HasPrincipalKey(a => new { a.Id, a.TenantId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(h => h.Phone).IsUnicode(false);
        builder.Property(h => h.TokenHash).IsUnicode(false);
        builder.HasIndex(h => h.PublicId).IsUnique();
        builder.HasIndex(h => new { h.TenantId, h.LocalDate, h.ExpiresAt });
        builder.HasIndex(h => new { h.TenantId, h.StartUtc });
        builder.HasIndex(h => new { h.Phone, h.ExpiresAt });

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_AppointmentHolds_Times", BookingConfigurationExtensions.TimesConstraint);
            t.HasCheckConstraint("CK_AppointmentHolds_Price", "[Price] >= 0");
        });
    }
}

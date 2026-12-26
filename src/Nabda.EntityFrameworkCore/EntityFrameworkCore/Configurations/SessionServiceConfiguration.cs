using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Scheduling;
using Nabda.Services;

namespace Nabda.EntityFrameworkCore.Configurations;

public class SessionServiceConfiguration : IEntityTypeConfiguration<SessionService>
{
    public void Configure(EntityTypeBuilder<SessionService> builder)
    {
        builder.ConfigureOwned();
        builder.HasOne<ScheduleSession>().WithMany(s => s.Services)
            .HasForeignKey(l => new { l.ScheduleSessionId, l.OwnerDoctorId })
            .HasPrincipalKey(s => new { s.Id, s.OwnerDoctorId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Service>().WithMany()
            .HasForeignKey(l => new { l.ServiceId, l.OwnerDoctorId })
            .HasPrincipalKey(s => new { s.Id, s.OwnerDoctorId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(l => new { l.ScheduleSessionId, l.ServiceId }).IsUnique().HasFilter("[IsDeleted] = 0");
    }
}

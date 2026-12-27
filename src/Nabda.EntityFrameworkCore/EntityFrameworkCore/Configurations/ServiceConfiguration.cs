using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Services;

namespace Nabda.EntityFrameworkCore.Configurations;

public class ServiceConfiguration : IEntityTypeConfiguration<Service>
{
    public void Configure(EntityTypeBuilder<Service> builder)
    {
        builder.ConfigureOwned();
        builder.HasAlternateKey(s => new { s.Id, s.OwnerDoctorId });

        builder.Property(s => s.Price).HasPrecision(10, 2);
        builder.Property(s => s.DepositAmount).HasPrecision(10, 2);

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Services_DurationMinutes",
                $"[DurationMinutes] BETWEEN {Service.MinDurationMinutes} AND {Service.MaxDurationMinutes}");
            t.HasCheckConstraint("CK_Services_BufferMinutes",
                $"[BufferMinutes] BETWEEN 0 AND {Service.MaxBufferMinutes}");
            t.HasCheckConstraint("CK_Services_Price", "[Price] >= 0");
            t.HasCheckConstraint("CK_Services_DepositAmount",
                "[DepositAmount] IS NULL OR ([DepositAmount] >= 0 AND [DepositAmount] <= [Price])");
        });
    }
}

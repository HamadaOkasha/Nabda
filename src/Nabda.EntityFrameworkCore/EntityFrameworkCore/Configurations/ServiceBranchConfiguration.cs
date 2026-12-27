using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Branches;
using Nabda.Services;

namespace Nabda.EntityFrameworkCore.Configurations;

public class ServiceBranchConfiguration : IEntityTypeConfiguration<ServiceBranch>
{
    public void Configure(EntityTypeBuilder<ServiceBranch> builder)
    {
        builder.ConfigureOwned();
        builder.HasOne<Service>().WithMany()
            .HasForeignKey(l => new { l.ServiceId, l.OwnerDoctorId })
            .HasPrincipalKey(s => new { s.Id, s.OwnerDoctorId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Branch>().WithMany()
            .HasForeignKey(l => new { l.BranchId, l.OwnerDoctorId })
            .HasPrincipalKey(b => new { b.Id, b.OwnerDoctorId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(l => new { l.ServiceId, l.BranchId }).IsUnique().HasFilter("[IsDeleted] = 0");
    }
}

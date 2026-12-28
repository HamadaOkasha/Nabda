using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Bookings;
using Nabda.Branches;
using Nabda.FollowUps;
using Nabda.MultiTenancy;
using Nabda.Services;

namespace Nabda.EntityFrameworkCore.Configurations;

public class FollowUpPolicyConfiguration : IEntityTypeConfiguration<FollowUpPolicy>
{
    public void Configure(EntityTypeBuilder<FollowUpPolicy> builder)
    {
        builder.ConfigureOwned();
        builder.Property(p => p.Id).HasColumnName("ServiceId").ValueGeneratedNever();
        builder.Property(p => p.Price).HasPrecision(10, 2);
        builder.Property(p => p.DepositAmount).HasPrecision(10, 2);
        builder.HasOne<Service>().WithOne()
            .HasForeignKey<FollowUpPolicy>(p => new { p.Id, p.OwnerDoctorId })
            .HasPrincipalKey<Service>(s => new { s.Id, s.OwnerDoctorId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class FollowUpPolicyBranchConfiguration : IEntityTypeConfiguration<FollowUpPolicyBranch>
{
    public void Configure(EntityTypeBuilder<FollowUpPolicyBranch> builder)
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

public class FollowUpEntitlementConfiguration : IEntityTypeConfiguration<FollowUpEntitlement>
{
    public void Configure(EntityTypeBuilder<FollowUpEntitlement> builder)
    {
        builder.HasOne<Tenant>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Restrict);
        // The key holds the tenant, so a row cannot refer to a visit of another clinic
        builder.HasOne<Appointment>().WithMany()
            .HasForeignKey(e => new { e.OriginalAppointmentId, e.TenantId })
            .HasPrincipalKey(a => new { a.Id, a.TenantId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(e => e.Price).HasPrecision(10, 2);
        builder.Property(e => e.DepositAmount).HasPrecision(10, 2);
        // A visit gives its follow-ups once
        builder.HasIndex(e => e.OriginalAppointmentId).IsUnique();
    }
}

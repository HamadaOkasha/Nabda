using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Branches;
using Nabda.MultiTenancy;
using Nabda.Offline;

namespace Nabda.EntityFrameworkCore.Configurations;

public class RegisteredDeviceConfiguration : IEntityTypeConfiguration<RegisteredDevice>
{
    public void Configure(EntityTypeBuilder<RegisteredDevice> builder)
    {
        builder.HasOne<Tenant>().WithMany().HasForeignKey(d => d.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Branch>().WithMany().HasForeignKey(d => d.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasAlternateKey(d => new { d.Id, d.TenantId });

        builder.HasIndex(d => d.PublicId).IsUnique();
        builder.HasIndex(d => new { d.TenantId, d.Code }).IsUnique().HasFilter("[Code] IS NOT NULL");
        // One device in each branch gives away the places of the clinic offline
        builder.HasIndex(d => new { d.TenantId, d.BranchId }).IsUnique()
            .HasDatabaseName("IX_RegisteredDevices_CanBook").HasFilter("[CanBook] = 1");

        builder.ToTable(t =>
        {
            t.HasCheckConstraint(
                "CK_RegisteredDevices_CanBook",
                $"[CanBook] = 0 OR [BranchId] IS NOT NULL AND [Status] = {(int)DeviceStatus.Approved}");
            t.HasCheckConstraint(
                "CK_RegisteredDevices_Code",
                $"[Code] BETWEEN 1 AND {RegisteredDevice.MaxCode} OR [Code] IS NULL AND [Status] <> {(int)DeviceStatus.Approved}");
        });
    }
}

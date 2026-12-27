using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Authorization.Login;
using Nabda.Authorization.Users;

namespace Nabda.EntityFrameworkCore;

public class KnownDeviceConfiguration : IEntityTypeConfiguration<KnownDevice>
{
    public void Configure(EntityTypeBuilder<KnownDevice> builder)
    {
        builder.HasIndex(d => new { d.TokenHash, d.UserId }).IsUnique();
        builder.HasIndex(d => new { d.UserId, d.ExpiresAt });
        builder.HasOne<User>().WithMany().HasForeignKey(d => d.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}

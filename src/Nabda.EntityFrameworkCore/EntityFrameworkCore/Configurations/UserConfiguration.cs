using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Authorization.Users;

namespace Nabda.EntityFrameworkCore;

public class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        // Portal users sign in with their phone number.
        builder.HasIndex(u => u.PhoneNumber);

        // ABP's index on the user name is not unique, and applicants are known by it: one account per phone.
        builder.HasIndex(u => u.NormalizedUserName, "IX_AbpUsers_HostNormalizedUserName").IsUnique()
            .HasFilter("[TenantId] IS NULL AND [IsDeleted] = 0");
    }
}

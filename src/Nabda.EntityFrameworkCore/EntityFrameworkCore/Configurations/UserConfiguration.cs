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
    }
}

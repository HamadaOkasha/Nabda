using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Authorization.Login;

namespace Nabda.EntityFrameworkCore;

public class LoginTicketConfiguration : IEntityTypeConfiguration<LoginTicket>
{
    public void Configure(EntityTypeBuilder<LoginTicket> builder)
    {
        builder.HasIndex(t => t.TokenHash).IsUnique();
    }
}

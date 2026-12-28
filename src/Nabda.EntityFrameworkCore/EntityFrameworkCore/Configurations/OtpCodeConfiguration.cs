using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Otp;

namespace Nabda.EntityFrameworkCore.Configurations;

public class OtpCodeConfiguration : IEntityTypeConfiguration<OtpCode>
{
    public void Configure(EntityTypeBuilder<OtpCode> builder)
    {
        builder.Property(c => c.Phone).IsRequired().HasMaxLength(OtpCode.MaxPhoneLength);
        builder.Property(c => c.ReferenceId).HasMaxLength(OtpCode.MaxReferenceIdLength);
        builder.Property(c => c.ClientIp).HasMaxLength(OtpCode.MaxClientIpLength);
        builder.Property(c => c.ClientNetwork).HasMaxLength(OtpCode.MaxClientIpLength);
        builder.Property(c => c.CodeHash).IsRequired().HasMaxLength(OtpCode.HashLength);
        builder.Property(c => c.ProofHash).HasMaxLength(OtpCode.HashLength);
        builder.Property(c => c.CodeSeed).HasMaxLength(OtpCode.SeedLength);

        builder.HasIndex(c => c.PublicId).IsUnique();
        builder.HasIndex(c => new { c.Phone, c.Purpose, c.CreationTime });
        builder.HasIndex(c => new { c.ClientIp, c.CreationTime });
        builder.HasIndex(c => new { c.ClientNetwork, c.CreationTime }).HasFilter("[ClientNetwork] IS NOT NULL");
        builder.HasIndex(c => c.CreationTime);
        builder.HasIndex(c => c.ExpiresAt);
        builder.HasIndex(c => c.SmsBackupAt).HasFilter("[SmsBackupAt] IS NOT NULL");
        builder.HasIndex(c => c.ProofHash).IsUnique().HasFilter("[ProofHash] IS NOT NULL");
    }
}

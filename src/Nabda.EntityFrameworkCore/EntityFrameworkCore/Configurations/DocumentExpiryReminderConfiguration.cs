using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Doctors;

namespace Nabda.EntityFrameworkCore.Configurations;

public class DocumentExpiryReminderConfiguration : IEntityTypeConfiguration<DocumentExpiryReminder>
{
    public void Configure(EntityTypeBuilder<DocumentExpiryReminder> builder)
    {
        builder.HasOne<DoctorDocument>().WithMany().HasForeignKey(r => r.DocumentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(r => new { r.DocumentId, r.Threshold }).IsUnique();
    }
}

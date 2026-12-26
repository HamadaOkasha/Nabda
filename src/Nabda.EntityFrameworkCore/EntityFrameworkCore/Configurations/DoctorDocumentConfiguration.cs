using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Doctors;
using Nabda.Files;

namespace Nabda.EntityFrameworkCore.Configurations;

public class DoctorDocumentConfiguration : IEntityTypeConfiguration<DoctorDocument>
{
    public void Configure(EntityTypeBuilder<DoctorDocument> builder)
    {
        builder.HasOne<Doctor>().WithMany().HasForeignKey(d => d.DoctorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(d => d.FileId).OnDelete(DeleteBehavior.Restrict);

        // 1 is Pending and 2 is Accepted.
        builder.HasIndex(d => new { d.DoctorId, d.Type }, "IX_DoctorDocuments_Pending").IsUnique()
            .HasFilter("[Status] = 1 AND [IsDeleted] = 0");
        builder.HasIndex(d => new { d.DoctorId, d.Type }, "IX_DoctorDocuments_Accepted").IsUnique()
            .HasFilter("[Status] = 2 AND [IsDeleted] = 0");

        // The filtered indexes above do not serve the foreign key or a doctor's list of documents.
        builder.HasIndex(d => d.DoctorId);
        builder.HasIndex(d => d.ExpiryDate);
    }
}

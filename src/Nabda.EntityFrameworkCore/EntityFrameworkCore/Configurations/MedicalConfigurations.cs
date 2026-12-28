using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Bookings;
using Nabda.Files;
using Nabda.Medical;
using Nabda.MultiTenancy;
using Nabda.Patients;

namespace Nabda.EntityFrameworkCore.Configurations;

// Every key holds the tenant, so a row cannot refer to a patient of another clinic
public class MedicalRecordConfiguration : IEntityTypeConfiguration<MedicalRecord>
{
    public void Configure(EntityTypeBuilder<MedicalRecord> builder)
    {
        builder.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasAlternateKey(r => new { r.Id, r.TenantId });
        builder.HasOne<TenantPatient>().WithMany()
            .HasForeignKey(r => new { r.TenantPatientId, r.TenantId })
            .HasPrincipalKey(p => new { p.Id, p.TenantId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(r => new { r.TenantId, r.TenantPatientId }).IsUnique();
    }
}

public class MedicalRecordVersionConfiguration : IEntityTypeConfiguration<MedicalRecordVersion>
{
    public void Configure(EntityTypeBuilder<MedicalRecordVersion> builder)
    {
        builder.HasOne<MedicalRecord>().WithMany()
            .HasForeignKey(v => new { v.MedicalRecordId, v.TenantId })
            .HasPrincipalKey(r => new { r.Id, r.TenantId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(v => new { v.MedicalRecordId, v.VersionNumber }).IsUnique();
    }
}

public class MedicalVisitConfiguration : IEntityTypeConfiguration<MedicalVisit>
{
    public void Configure(EntityTypeBuilder<MedicalVisit> builder)
    {
        builder.HasOne<Tenant>().WithMany().HasForeignKey(v => v.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasAlternateKey(v => new { v.Id, v.TenantId });
        builder.HasOne<Appointment>().WithMany()
            .HasForeignKey(v => new { v.AppointmentId, v.TenantId })
            .HasPrincipalKey(a => new { a.Id, a.TenantId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TenantPatient>().WithMany()
            .HasForeignKey(v => new { v.TenantPatientId, v.TenantId })
            .HasPrincipalKey(p => new { p.Id, p.TenantId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(v => new { v.TenantId, v.AppointmentId }).IsUnique();
        builder.HasIndex(v => new { v.TenantId, v.TenantPatientId });
    }
}

public class MedicalVisitVersionConfiguration : IEntityTypeConfiguration<MedicalVisitVersion>
{
    public void Configure(EntityTypeBuilder<MedicalVisitVersion> builder)
    {
        builder.HasOne<MedicalVisit>().WithMany()
            .HasForeignKey(v => new { v.MedicalVisitId, v.TenantId })
            .HasPrincipalKey(v => new { v.Id, v.TenantId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(v => new { v.MedicalVisitId, v.VersionNumber }).IsUnique();
        builder.ToTable(t => t.HasCheckConstraint(
            "CK_MedicalVisitVersions_Voided", "[IsVoided] = 0 OR [VoidReason] IS NOT NULL"));
    }
}

public class MedicalAttachmentConfiguration : IEntityTypeConfiguration<MedicalAttachment>
{
    public void Configure(EntityTypeBuilder<MedicalAttachment> builder)
    {
        builder.HasOne<Tenant>().WithMany().HasForeignKey(a => a.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TenantPatient>().WithMany()
            .HasForeignKey(a => new { a.TenantPatientId, a.TenantId })
            .HasPrincipalKey(p => new { p.Id, p.TenantId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MedicalVisit>().WithMany()
            .HasForeignKey(a => new { a.MedicalVisitId, a.TenantId })
            .HasPrincipalKey(v => new { v.Id, v.TenantId })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(a => a.FileId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(a => a.FileId).IsUnique();
        builder.HasIndex(a => new { a.TenantId, a.TenantPatientId });
        builder.ToTable(t => t.HasCheckConstraint(
            "CK_MedicalAttachments_Removed", "[RemovedAt] IS NULL OR ([RemovedByUserId] IS NOT NULL AND [RemovedReason] IS NOT NULL)"));
    }
}

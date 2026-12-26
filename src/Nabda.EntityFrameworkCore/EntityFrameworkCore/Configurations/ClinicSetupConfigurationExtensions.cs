using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Data;
using Nabda.Doctors;
using Nabda.MultiTenancy;

namespace Nabda.EntityFrameworkCore.Configurations;

internal static class ClinicSetupConfigurationExtensions
{
    /// <summary>What every <see cref="IHasOwnerDoctor"/> table of the clinic setup has.</summary>
    public static void ConfigureOwned<TEntity>(this EntityTypeBuilder<TEntity> builder)
        where TEntity : class, IHasOwnerDoctor
    {
        builder.HasOne<Doctor>().WithMany().HasForeignKey(nameof(IHasOwnerDoctor.OwnerDoctorId))
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(nameof(IHasOwnerDoctor.TenantId))
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(nameof(IHasOwnerDoctor.TenantId), nameof(IHasOwnerDoctor.OwnerDoctorId));
    }
}

/*
 * Links between owned tables are foreign keys on (parent ID, OwnerDoctorId), so that a row cannot refer to another
 * doctor's row, and so not to another clinic's: a clinic is one doctor. TenantId is left out because it is null before
 * payment and is filled in later, one table after the other.
 */

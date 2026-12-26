using Abp.Domain.Entities;
using Abp.Domain.Entities.Auditing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Nabda.Data;

namespace Nabda.Tests.Isolation;

// Test-only entities, one for each filtered data type. Nabda.SqlTests compiles this file too.

public class SampleBranch : FullAuditedEntity, IHasOwnerDoctor
{
    public int? TenantId { get; set; }

    public int OwnerDoctorId { get; set; }

    public string Name { get; set; }
}

public class SampleAppointment : FullAuditedEntity<long>, IClinicData
{
    public int TenantId { get; set; }

    public string Note { get; set; }

    public int? GroupId { get; set; }
}

/// <summary>A parent whose deletion cascades to clinic data.</summary>
public class SampleGroup : Entity
{
}

/// <summary>Adds the sample entities before OnModelCreating, so that they get the same filters as real ones.</summary>
public class SampleModelCustomizer : ModelCustomizer
{
    public SampleModelCustomizer(ModelCustomizerDependencies dependencies)
        : base(dependencies)
    {
    }

    public override void Customize(ModelBuilder modelBuilder, DbContext context)
    {
        modelBuilder.Entity<SampleBranch>();
        modelBuilder.Entity<SampleAppointment>()
            .HasOne<SampleGroup>().WithMany().HasForeignKey(a => a.GroupId).OnDelete(DeleteBehavior.Cascade);

        base.Customize(modelBuilder, context);
    }
}

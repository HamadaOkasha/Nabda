using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nabda.Privacy;

namespace Nabda.EntityFrameworkCore.Configurations;

public class PersonalDataRequestConfiguration : IEntityTypeConfiguration<PersonalDataRequest>
{
    public void Configure(EntityTypeBuilder<PersonalDataRequest> builder)
    {
        builder.HasIndex(r => new { r.ClosedAt, r.DueOn });
        builder.HasIndex(r => r.Phone);
    }
}

public class DataBreachIncidentConfiguration : IEntityTypeConfiguration<DataBreachIncident>
{
    public void Configure(EntityTypeBuilder<DataBreachIncident> builder)
    {
        builder.HasIndex(i => i.DiscoveredAt);
    }
}

using Abp.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Nabda.EntityFrameworkCore.Configurations;

/// <summary>The tables are ABP's. The worker that deletes old notices finds them by their age.</summary>
public class UserNoticeConfiguration : IEntityTypeConfiguration<UserNotificationInfo>
{
    public void Configure(EntityTypeBuilder<UserNotificationInfo> builder)
    {
        builder.HasIndex(n => n.CreationTime);
    }
}

/// <inheritdoc cref="UserNoticeConfiguration"/>
public class NoticeConfiguration : IEntityTypeConfiguration<TenantNotificationInfo>
{
    public void Configure(EntityTypeBuilder<TenantNotificationInfo> builder)
    {
        builder.HasIndex(n => n.CreationTime);
    }
}

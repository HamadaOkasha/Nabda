﻿﻿using Abp.Zero.EntityFrameworkCore;
using Nabda.Auditing;
using Nabda.Authorization.Login;
using Nabda.Authorization.Roles;
using Nabda.Authorization.Users;
using Nabda.Doctors;
using Nabda.Files;
using Nabda.MultiTenancy;
using Nabda.Outbox;
using Nabda.Geography;
using Nabda.Specialties;
using Nabda.Notifications;
using Nabda.Otp;
using Microsoft.EntityFrameworkCore;

namespace Nabda.EntityFrameworkCore;

public partial class NabdaDbContext : AbpZeroDbContext<Tenant, Role, User, NabdaDbContext>
{
    /* Define a DbSet for each entity of the application */

    public DbSet<RefreshToken> RefreshTokens { get; set; }

    public DbSet<LoginTicket> LoginTickets { get; set; }

    public DbSet<OutboxMessage> OutboxMessages { get; set; }

    public DbSet<StoredFile> StoredFiles { get; set; }

    public DbSet<SensitiveAccessLog> SensitiveAccessLogs { get; set; }

    public DbSet<Doctor> Doctors { get; set; }
    public DbSet<DoctorApplication> DoctorApplications { get; set; }
    public DbSet<DoctorApplicationStatusHistory> DoctorApplicationStatusHistory { get; set; }
    public DbSet<DoctorDocument> DoctorDocuments { get; set; }
    public DbSet<DoctorProfileChange> DoctorProfileChanges { get; set; }
    public DbSet<DocumentExpiryReminder> DocumentExpiryReminders { get; set; }

    public DbSet<GeoUnit> GeoUnits { get; set; }

    public DbSet<Specialty> Specialties { get; set; }

    public DbSet<NotificationTemplate> NotificationTemplates { get; set; }

    public DbSet<NotificationLog> NotificationLogs { get; set; }

    public DbSet<OtpCode> OtpCodes { get; set; }

    public DbSet<KnownDevice> KnownDevices { get; set; }

    public NabdaDbContext(DbContextOptions<NabdaDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(NabdaDbContext).Assembly);

        ConfigureDataIsolation(modelBuilder); // Last: it looks at every configured entity
    }
}

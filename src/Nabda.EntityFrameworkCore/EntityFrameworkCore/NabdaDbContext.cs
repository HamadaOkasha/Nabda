using Abp.Zero.EntityFrameworkCore;
using Nabda.Authorization.Roles;
using Nabda.Authorization.Users;
using Nabda.Doctors;
using Nabda.Geography;
using Nabda.MultiTenancy;
using Nabda.Specialties;
using Microsoft.EntityFrameworkCore;

namespace Nabda.EntityFrameworkCore;

public class NabdaDbContext : AbpZeroDbContext<Tenant, Role, User, NabdaDbContext>
{
    /* Define a DbSet for each entity of the application */
    public DbSet<Doctor> Doctors { get; set; }
    public DbSet<DoctorApplication> DoctorApplications { get; set; }
    public DbSet<DoctorApplicationStatusHistory> DoctorApplicationStatusHistory { get; set; }
    public DbSet<DoctorDocument> DoctorDocuments { get; set; }
    public DbSet<DoctorProfileChange> DoctorProfileChanges { get; set; }
    public DbSet<DocumentExpiryReminder> DocumentExpiryReminders { get; set; }
    public DbSet<GeoUnit> GeoUnits { get; set; }
    public DbSet<Specialty> Specialties { get; set; }

    public NabdaDbContext(DbContextOptions<NabdaDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(NabdaDbContext).Assembly);
    }
}

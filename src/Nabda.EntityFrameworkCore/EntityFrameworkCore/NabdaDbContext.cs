﻿﻿using Abp.Zero.EntityFrameworkCore;
using Nabda.Auditing;
using Nabda.Authorization.Login;
using Nabda.Authorization.Roles;
using Nabda.Authorization.Users;
using Nabda.Doctors;
using Nabda.Files;
using Nabda.FollowUps;
using Nabda.Absences;
using Nabda.Medical;
using Nabda.MultiTenancy;
using Nabda.Outbox;
using Nabda.Geography;
using Nabda.Specialties;
using Nabda.Notifications;
using Nabda.Offline;
using Nabda.Otp;
using Nabda.Services;
using Nabda.Privacy;
using Nabda.PublicPages;
using Nabda.Scheduling;
using Nabda.Patients;
using Nabda.Payments;
using Nabda.Branches;
using Nabda.Bookings;
using Nabda.Queue;
using Nabda.Subscriptions;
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
    public DbSet<DoctorSlug> DoctorSlugs { get; set; }
    public DbSet<DocumentExpiryReminder> DocumentExpiryReminders { get; set; }

    public DbSet<GeoUnit> GeoUnits { get; set; }

    public DbSet<Specialty> Specialties { get; set; }

    public DbSet<NotificationTemplate> NotificationTemplates { get; set; }

    public DbSet<PersonalDataRequest> PersonalDataRequests { get; set; }

    public DbSet<DataBreachIncident> DataBreachIncidents { get; set; }

    public DbSet<NotificationLog> NotificationLogs { get; set; }

    public DbSet<OtpCode> OtpCodes { get; set; }

    public DbSet<KnownDevice> KnownDevices { get; set; }

    public DbSet<Branch> Branches { get; set; }
    public DbSet<Service> Services { get; set; }
    public DbSet<ProcedureRequirement> ProcedureRequirements { get; set; }
    public DbSet<ServiceBranch> ServiceBranches { get; set; }
    public DbSet<ScheduleSession> ScheduleSessions { get; set; }
    public DbSet<ScheduleBreak> ScheduleBreaks { get; set; }
    public DbSet<SessionService> SessionServices { get; set; }
    public DbSet<ScheduleException> ScheduleExceptions { get; set; }
    public DbSet<DoctorSettings> DoctorSettings { get; set; }
    public DbSet<ClinicPaymentAccount> ClinicPaymentAccounts { get; set; }

    public DbSet<Patient> Patients { get; set; }
    public DbSet<PatientConsent> PatientConsents { get; set; }
    public DbSet<TenantPatient> TenantPatients { get; set; }

    public DbSet<AppointmentHold> AppointmentHolds { get; set; }
    public DbSet<Appointment> Appointments { get; set; }
    public DbSet<AppointmentPayment> AppointmentPayments { get; set; }
    public DbSet<AppointmentCharge> AppointmentCharges { get; set; }
    public DbSet<PaymentVerificationLog> PaymentVerificationLogs { get; set; }
    public DbSet<PaymentRefund> PaymentRefunds { get; set; }
    public DbSet<AppointmentStatusHistory> AppointmentStatusHistory { get; set; }
    public DbSet<QueueEntry> QueueEntries { get; set; }
    public DbSet<QueueStatusHistory> QueueStatusHistories { get; set; }
    public DbSet<FollowUpPolicy> FollowUpPolicies { get; set; }
    public DbSet<FollowUpPolicyBranch> FollowUpPolicyBranches { get; set; }
    public DbSet<FollowUpEntitlement> FollowUpEntitlements { get; set; }
    public DbSet<EmergencyClosureEvent> EmergencyClosureEvents { get; set; }
    public DbSet<EmergencyClosureTarget> EmergencyClosureTargets { get; set; }
    public DbSet<EmergencyClosureAppointment> EmergencyClosureAppointments { get; set; }
    public DbSet<EmergencyRescheduleOffer> EmergencyRescheduleOffers { get; set; }
    public DbSet<MedicalRecord> MedicalRecords { get; set; }
    public DbSet<MedicalRecordVersion> MedicalRecordVersions { get; set; }
    public DbSet<MedicalVisit> MedicalVisits { get; set; }
    public DbSet<MedicalVisitVersion> MedicalVisitVersions { get; set; }
    public DbSet<MedicalAttachment> MedicalAttachments { get; set; }
    public DbSet<RegisteredDevice> RegisteredDevices { get; set; }
    public DbSet<SyncOperation> SyncOperations { get; set; }
    public DbSet<SyncConflict> SyncConflicts { get; set; }
    public DbSet<IdempotencyRecord> IdempotencyRecords { get; set; }

    public DbSet<SubscriptionPlan> SubscriptionPlans { get; set; }
    public DbSet<Subscription> Subscriptions { get; set; }
    public DbSet<SubscriptionPeriod> SubscriptionPeriods { get; set; }

    public DbSet<SubscriptionReminder> SubscriptionReminders { get; set; }

    public DbSet<PageReport> PageReports { get; set; }

    public DbSet<PaymentRequest> PaymentRequests { get; set; }
    public DbSet<PlatformPayment> PlatformPayments { get; set; }

    public DbSet<PlatformRefund> PlatformRefunds { get; set; }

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

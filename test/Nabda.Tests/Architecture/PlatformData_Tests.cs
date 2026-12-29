using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Nabda.Auditing;
using Nabda.Authorization.Login;
using Nabda.Authorization.Users;
using Nabda.Bookings;
using Nabda.Data;
using Nabda.Doctors;
using Nabda.EntityFrameworkCore;
using Nabda.Files;
using Nabda.Geography;
using Nabda.Medical;
using Nabda.Monitoring;
using Nabda.Notifications;
using Nabda.Otp;
using Nabda.Patients;
using Nabda.Outbox;
using Nabda.Payments;
using Nabda.Privacy;
using Nabda.PublicPages;
using Nabda.Reports;
using Nabda.Specialties;
using Nabda.Staff;
using Nabda.Subscriptions;
using Nabda.Users;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Architecture;

/// <summary>
/// No filter protects platform rows and users (docs/Database_Design.md, section 1), so only the classes named here may
/// reach them through a repository, and no platform row leads into a clinic's data.
/// </summary>
public class PlatformData_Tests : NabdaTestBase
{
    private static readonly (Type Class, string Reason)[] AllowedRepositoryUsers =
    {
        (typeof(DoctorRegistrationManager), "Creates a doctor and looks for the account of the phone"),
        (typeof(DoctorApplicationManager), "The rules of an application, found from the signed-in account"),
        (typeof(DoctorDocumentManager), "A doctor's uploads, for the doctor of the signed-in account"),
        (typeof(DoctorReviewManager), "What a reviewer decides, for callers that need Platform.Doctors.ReviewLicense"),
        (typeof(GuestAppointmentAppService), "The doctor of the appointment whose number and phone the patient gave"),
        (typeof(MessageUsage), "Only counts the messages of one clinic"),
        (typeof(ClinicPatients), "Only the patients of the current clinic, through its own TenantPatients"),
        (typeof(StaffManager), "The receptionists of the current clinic"),
        (typeof(ClinicActivationManager), "Creates and extends clinics, for callers that need Platform permissions"),
        (typeof(ClinicActivationAppService), "Needs Platform permissions"),
        (typeof(PlatformPaymentManager), "Records a payment, for ClinicActivationManager"),
        (typeof(PaymentRequestManager), "A doctor's own receipt, and decisions for callers that need Platform.Payments.Confirm"),
        (typeof(PaymentRequestAppService), "Needs Platform.Payments.Confirm"),
        (typeof(DoctorPaymentAppService), "The plans, and the payments of the doctor of the signed-in account"),
        (typeof(PlatformReceiptFileAccessPolicy), "Checks who may read a receipt"),
        (typeof(PlatformDashboardAppService), "Needs Platform.Dashboard, and gives only counts and sums"),
        (typeof(PlanAppService), "Needs Platform.Plans or Platform.Payments.Confirm"),
        (typeof(SubscriptionAppService), "The subscription of the caller's own clinic"),
        (typeof(SubscriptionStatus), "Whether the clinic that is asked about may take bookings"),
        (typeof(DoctorReviewAppService), "Needs Platform.Doctors.ReviewLicense"),
        (typeof(DoctorProfileChangeManager), "A doctor's own request, found from the signed-in account"),
        (typeof(DocumentExpiryManager), "Reminds of expiring documents, for the worker only"),
        (typeof(SubscriptionReminderManager), "Reminds of subscriptions that end, for the worker only"),
        (typeof(SensitiveAccessRecorder), "Only adds to the log of who read medical records"),
        (typeof(MedicalAuthors), "The names of the users of the current clinic, for who may read its medical records"),
        (typeof(OldRecordsCleaner), "Deletes expired requests, tickets, sessions and closed reports and old logs, for the worker only"),
        (typeof(DoctorNotification), "Reads the phone number of the doctor a message is for"),
        (typeof(DoctorStatusManager), "The only way to change a status"),
        (typeof(DoctorDocumentFileAccessPolicy), "Checks who may read a doctor's document"),
        (typeof(DoctorProfileImageFileAccessPolicy), "Checks who may read a doctor's photo"),
        (typeof(DoctorSlugManager), "Changes the page link of one doctor, for callers that hold the lock of that doctor"),
        (typeof(PublicDoctorFinder), "Finds only doctors who have a public page"),
        (typeof(PublicDoctorAppService), "The names of the specialty and places on a public page"),
        (typeof(PublicDirectoryAppService), "The names of specialties and places, and the doctors that PublicDoctorFinder returns"),
        (typeof(PageReportManager), "Adds a visitor's report, and closes them for PageReportAppService"),
        (typeof(PageReportAppService), "Needs Platform.Doctors.Hide"),
        (typeof(DoctorPageAppService), "The page link of the doctor whom DoctorAccess allows"),
        (typeof(DoctorIdLookup), "Finds the doctor of the account that is signing in"),
        (typeof(DoctorSpecialtyUsage), "Only asks whether a specialty is in use"),
        (typeof(UserStore), "ABP Identity's store, used through UserManager"),
        (typeof(UserAppService), "Needs Pages.Users, and without a tenant it manages platform staff only"),
        (typeof(LoginAccountChecker), "Reads the one account that is signing in"),
        (typeof(PasswordLoginManager), "Finds the accounts of a phone number or staff name that is signing in"),
        (typeof(PasswordResetManager), "Finds the accounts of a phone number that was proven with a code"),
        (typeof(PasswordChangedNotification), "Reads the phone number of the account whose password was changed"),
        (typeof(KnownDeviceManager), "Remembers the devices that signed in to an account"),
        (typeof(LoginTicketManager), "Issues and consumes login tickets"),
        (typeof(RefreshTokenManager), "Issues, rotates and revokes refresh tokens"),
        (typeof(StoredFileManager), "Checks who may read a file and records sensitive access"),
        (typeof(GeoUnitManager), "The rules of the geography units"),
        (typeof(GeoUnitAppService), "Needs Platform.Geography, except for reading the active units"),
        (typeof(SpecialtyManager), "The rules of the specialties"),
        (typeof(SpecialtyAppService), "Needs Platform.Specialties, except for reading the active specialties"),
        (typeof(BookingEligibility), "Tells only whether a doctor can be booked, and why not"),
        (typeof(DoctorAccess), "Finds the caller's own doctor and checks that both accounts are active"),
        (typeof(NotificationManager), "Reads the templates and writes the notification log"),
        (typeof(OtpManager), "The rules of one-time codes"),
        (typeof(Nabda.Outbox.Outbox), "Only adds messages"),
        (typeof(OutboxProcessor), "Delivers the messages to their handlers"),
        (typeof(PatientManager), "Finds the patient of a booking by the phone and name that were given"),
        (typeof(PatientAccountManager), "The account of a proven phone, and the patients that it may see"),
        (typeof(PatientAccountBookings), "The appointments of the signed-in patient, with the names of their doctors"),
        (typeof(PhoneBookings), "Counts what a phone has booked, for its limits, and whether it is the doctor's own"),
        (typeof(AppointmentPaymentAppService), "The names of the users of the current clinic who added a charge"),
        (typeof(BookingManager), "Reads the phone of the patient whose appointment moves"),
        (typeof(PatientNotification), "Reads the phone and doctor of the appointment a message is about"),
        (typeof(StaffNotice), "Finds the staff of the clinic of an appointment, or the platform staff, that a notice is for"),
        (typeof(MessageTexts), "Reads the texts that platform staff have replaced"),
        (typeof(MessageTextAppService), "Needs Platform.NotificationTemplates"),
        (typeof(RevenueReportAppService), "Needs Platform.Reports, and gives only counts and sums"),
        (typeof(AuditLogAppService), "Needs Platform.AuditLogs, and shows only what platform staff did"),
        (typeof(SystemStatusAppService), "Needs Platform.Monitoring, and gives only counts"),
        (typeof(PersonalDataRequestManager), "The requests of the signed-in patient, and those that PrivacyAppService handles"),
        (typeof(PrivacyAppService), "Needs Platform.Privacy"),
        (typeof(BookingTransaction), "Keeps the idempotency records, and checks that the doctor is the clinic's")
    };

    [Fact]
    public void Repositories_Of_Platform_Rows_And_Users_Should_Be_Used_Only_Where_Allowed()
    {
        Problems(NabdaCode.Classes, AllowedRepositoryUsers).ShouldBeEmpty();
    }

    [Fact]
    public void Should_Report_Repository_Users_That_Are_Not_Allowed_And_Entries_That_Are_Not_Needed()
    {
        var classes = new[]
        {
            typeof(UsesPlatformRepository), typeof(UsesUserRepository), typeof(UsesSpecialInterfaces),
            typeof(UsesLazyRepository), typeof(UsesPropertyInjection), typeof(Allowed), typeof(UsesOtherRepository)
        };

        Problems(classes, (typeof(Allowed), "reason"), (typeof(UsesOtherRepository), "reason")).ShouldBe(new[]
        {
            "UsesPlatformRepository uses a repository of Specialty",
            "UsesUserRepository uses a repository of User",
            "UsesSpecialInterfaces uses a repository of OtpCode",
            "UsesSpecialInterfaces uses a repository of OutboxMessage",
            "UsesLazyRepository uses a repository of Specialty",
            "UsesPropertyInjection uses a repository of Specialty",
            "UsesOtherRepository is allowed but uses none"
        });
    }

    [Fact]
    public async Task No_Platform_Entity_Should_Have_A_Foreign_Key_To_A_Clinic_Or_Owned_Entity()
    {
        using var unitOfWork = Resolve<IUnitOfWorkManager>().Begin();
        var model = (await Resolve<IDbContextProvider<NabdaDbContext>>().GetDbContextAsync()).Model;

        LinksIntoClinics(model).ShouldBeEmpty();
    }

    [Fact]
    public void Should_Report_Foreign_Keys_From_Platform_Entities_Into_Clinics()
    {
        var modelBuilder = new ModelBuilder();
        modelBuilder.Entity<LinkingPlatformRow>(b =>
        {
            b.HasOne<ClinicRow>().WithMany().HasForeignKey(r => r.ClinicRowId);
            b.HasOne<OwnedRow>().WithMany().HasForeignKey(r => r.OwnedRowId);
            b.HasOne<OtherPlatformRow>().WithMany().HasForeignKey(r => r.PlatformRowId);
        });
        // The other direction is allowed
        modelBuilder.Entity<ClinicRow>().HasOne<OtherPlatformRow>().WithMany().HasForeignKey(r => r.PlatformRowId);

        LinksIntoClinics(modelBuilder.Model).ShouldBe(new[]
        {
            "LinkingPlatformRow has a foreign key to ClinicRow",
            "LinkingPlatformRow has a foreign key to OwnedRow"
        }, ignoreOrder: true);
    }

    private static List<string> Problems(IEnumerable<Type> classes, params (Type Class, string Reason)[] allowed)
    {
        var used = classes
            .SelectMany(c => GuardedRepositories(c).Select(entity => (Class: c, Entity: entity)))
            .ToList();

        return used
            .Where(u => allowed.All(a => a.Class != u.Class))
            .Select(u => $"{u.Class.Name} uses a repository of {u.Entity.Name}")
            .Concat(allowed
                .Where(a => used.All(u => u.Class != a.Class))
                .Select(a => $"{a.Class.Name} is allowed but uses none"))
            .ToList();
    }

    // The guarded entities whose repositories a class gets injected, through its constructor or a property
    private static IEnumerable<Type> GuardedRepositories(Type type)
    {
        return type.GetConstructors().SelectMany(c => c.GetParameters()).Select(p => p.ParameterType)
            .Concat(type.GetProperties().Where(p => p.SetMethod?.IsPublic == true).Select(p => p.PropertyType))
            .SelectMany(RepositoryEntities)
            .Where(e => e == typeof(User) || e.IsDefined(typeof(PlatformDataAttribute)))
            .Distinct();
    }

    private static IEnumerable<Type> RepositoryEntities(Type type)
    {
        var repositories = type.GetInterfaces().Append(type)
            .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRepository<,>))
            .Select(i => i.GetGenericArguments()[0]);

        // Also inside a wrapper, such as Lazy<>
        return repositories.Concat(type.GetGenericArguments().SelectMany(RepositoryEntities));
    }

    private static List<string> LinksIntoClinics(IReadOnlyModel model)
    {
        return model.GetEntityTypes()
            .Where(t => t.ClrType.IsDefined(typeof(PlatformDataAttribute)))
            .SelectMany(t => t.GetForeignKeys())
            .Where(k => typeof(IClinicData).IsAssignableFrom(k.PrincipalEntityType.ClrType)
                        || typeof(IHasOwnerDoctor).IsAssignableFrom(k.PrincipalEntityType.ClrType))
            .Select(k => $"{k.DeclaringEntityType.ClrType.Name} has a foreign key to {k.PrincipalEntityType.ClrType.Name}")
            .ToList();
    }

    private class UsesPlatformRepository
    {
        public UsesPlatformRepository(IRepository<Specialty> specialties)
        {
        }
    }

    private class UsesUserRepository
    {
        public UsesUserRepository(IRepository<User, long> users)
        {
        }
    }

    private class UsesSpecialInterfaces
    {
        public UsesSpecialInterfaces(IOtpCodeRepository codes, IOutboxMessageRepository messages)
        {
        }
    }

    private class UsesLazyRepository
    {
        public UsesLazyRepository(Lazy<IRepository<Specialty>> specialties)
        {
        }
    }

    private class UsesPropertyInjection
    {
        public IRepository<Specialty> Specialties { get; set; }
    }

    private class Allowed
    {
        public Allowed(IRepository<Specialty> specialties)
        {
        }
    }

    private class UsesOtherRepository
    {
        public UsesOtherRepository(IRepository<Nabda.MultiTenancy.Tenant> tenants)
        {
        }
    }

    [PlatformData]
    private class LinkingPlatformRow : Entity
    {
        public int ClinicRowId { get; set; }

        public int OwnedRowId { get; set; }

        public int PlatformRowId { get; set; }
    }

    [PlatformData]
    private class OtherPlatformRow : Entity
    {
    }

    private class ClinicRow : Entity, IClinicData
    {
        public int TenantId { get; set; }

        public int PlatformRowId { get; set; }
    }

    private class OwnedRow : Entity, IHasOwnerDoctor
    {
        public int? TenantId { get; set; }

        public int OwnerDoctorId { get; set; }
    }
}

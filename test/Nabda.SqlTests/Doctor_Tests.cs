using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.Runtime.Session;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Users;
using Nabda.Doctors;
using Nabda.Files;
using Nabda.Specialties;
using Shouldly;
using System;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

public class Doctor_Tests : NabdaSqlTestBase
{
    public Doctor_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
    }

    [Fact]
    public async Task Database_Should_Keep_Accounts_Links_And_Licences_Unique()
    {
        var first = await CreateDoctorAsync(d => d.LicenseNumber = "1111");
        // Any number of doctors may have no licence number and no clinic.
        await CreateDoctorAsync();
        await CreateDoctorAsync();

        await ShouldBeRefusedAsync(() => CreateDoctorAsync(d => d.LicenseNumber = "١١-١١"));
        await ShouldBeRefusedAsync(() => CreateDoctorAsync(d => d.UserId = first.UserId));
        await ShouldBeRefusedAsync(() => CreateDoctorAsync(d => d.Slug = first.Slug));

        // A deleted doctor frees the licence number.
        await InUnitOfWorkAsync(() => Resolve<IRepository<Doctor>>().DeleteAsync(first.Id));
        await CreateDoctorAsync(d => d.LicenseNumber = "1111");

        await InsertAsync(new DoctorApplication { DoctorId = first.Id });
        await ShouldBeRefusedAsync(() => InsertAsync(new DoctorApplication { DoctorId = first.Id }));
    }

    [Fact]
    public async Task Database_Should_Allow_One_Pending_And_One_Accepted_Document_Of_A_Type()
    {
        var doctor = await CreateDoctorAsync();
        var old = await CreateDocumentAsync(doctor.Id);
        await ShouldBeRefusedAsync(() => CreateDocumentAsync(doctor.Id));
        await CreateDocumentAsync(doctor.Id, DocumentType.SyndicateCard);

        await ChangeAsync(old.Id, DocumentStatus.Accepted);
        var renewal = await CreateDocumentAsync(doctor.Id);
        await ShouldBeRefusedAsync(() => ChangeAsync(renewal.Id, DocumentStatus.Accepted));

        // Accepting a renewal: the old document goes first, in the same transaction.
        await InUnitOfWorkAsync(async () =>
        {
            var documents = Resolve<IRepository<DoctorDocument, long>>();
            var manager = Resolve<DoctorStatusManager>();
            manager.Change(await documents.GetAsync(old.Id), DocumentStatus.Superseded);
            await Resolve<IUnitOfWorkManager>().Current.SaveChangesAsync();
            using (Resolve<IAbpSession>().Use(null, 1))
            {
                manager.Change(await documents.GetAsync(renewal.Id), DocumentStatus.Accepted);
            }
        });

        // Rejected and superseded documents do not count.
        var rejected = await CreateDocumentAsync(doctor.Id);
        await ChangeAsync(rejected.Id, DocumentStatus.Rejected);
        await CreateDocumentAsync(doctor.Id);
    }

    [Fact]
    public async Task Database_Should_Allow_One_Pending_Change_Per_Doctor_And_One_Reminder_Per_Threshold()
    {
        var doctor = await CreateDoctorAsync();
        await InsertAsync(new DoctorProfileChange
        {
            DoctorId = doctor.Id, NewName = "Old request", Status = ProfileChangeStatus.Rejected
        });
        await InsertAsync(new DoctorProfileChange { DoctorId = doctor.Id, NewName = "First" });
        await ShouldBeRefusedAsync(() =>
            InsertAsync(new DoctorProfileChange { DoctorId = doctor.Id, NewName = "Second" }));

        var document = await CreateDocumentAsync(doctor.Id);
        DocumentExpiryReminder Reminder(ExpiryThreshold threshold) =>
            new() { DocumentId = document.Id, Threshold = threshold };

        await InsertAsync(Reminder(ExpiryThreshold.SixtyDays));
        await InsertAsync(Reminder(ExpiryThreshold.ThirtyDays));
        await ShouldBeRefusedAsync(() => InsertAsync(Reminder(ExpiryThreshold.SixtyDays)));
    }

    [Fact]
    public async Task A_Second_Reviewer_Should_Be_Refused()
    {
        var doctor = await CreateDoctorAsync();
        var application = await InsertAsync(new DoctorApplication { DoctorId = doctor.Id });
        var repository = Resolve<IRepository<DoctorApplication>>();

        await ChangeAsync(application.Id, ApplicationStatus.LicenseReview);

        await Should.ThrowAsync<AbpDbConcurrencyException>(() => InUnitOfWorkAsync(async () =>
        {
            var mine = await repository.GetAsync(application.Id);

            // Someone else decides between my reading and my saving.
            await ChangeAsync(application.Id, ApplicationStatus.LicenseRejected);

            await Resolve<DoctorStatusManager>().ChangeAsync(mine, ApplicationStatus.Published);
        }));

        await InUnitOfWorkAsync(async () =>
        {
            (await repository.GetAsync(application.Id)).Status.ShouldBe(ApplicationStatus.LicenseRejected);

            // Neither the status nor the history of the refused decision was saved.
            (await Resolve<IRepository<DoctorApplicationStatusHistory, long>>()
                .CountAsync(h => h.ApplicationId == application.Id)).ShouldBe(2);
        });
    }

    [Fact]
    public async Task Database_Should_Reject_Missing_References()
    {
        var doctor = await CreateDoctorAsync();

        await ShouldBeRefusedAsync(() => CreateDoctorAsync(d => d.UserId = long.MaxValue));
        await ShouldBeRefusedAsync(() => CreateDoctorAsync(d => d.SpecialtyId = int.MaxValue));
        await ShouldBeRefusedAsync(() => CreateDoctorAsync(d => d.TenantId = int.MaxValue));
        await ShouldBeRefusedAsync(() => InsertAsync(new DoctorApplication { DoctorId = int.MaxValue }));
        await ShouldBeRefusedAsync(() =>
            InsertAsync(new DoctorApplication { DoctorId = doctor.Id, EditionId = int.MaxValue }));
        await ShouldBeRefusedAsync(() =>
            InsertAsync(new DoctorApplication { DoctorId = doctor.Id, TenantId = int.MaxValue }));
        await ShouldBeRefusedAsync(() => InsertAsync(
            new DoctorApplicationStatusHistory { ApplicationId = int.MaxValue }));
        await ShouldBeRefusedAsync(() => CreateDocumentAsync(int.MaxValue));
        await ShouldBeRefusedAsync(() => CreateDocumentAsync(doctor.Id, fileId: Guid.NewGuid()));
        await ShouldBeRefusedAsync(() => CreateDoctorAsync(d => d.ProfileImageId = Guid.NewGuid()));
        await ShouldBeRefusedAsync(() => InsertAsync(new DoctorProfileChange { DoctorId = int.MaxValue }));
        await ShouldBeRefusedAsync(() => InsertAsync(
            new DoctorProfileChange { DoctorId = doctor.Id, NewSpecialtyId = int.MaxValue }));
        await ShouldBeRefusedAsync(() => InsertAsync(new DocumentExpiryReminder { DocumentId = long.MaxValue }));
    }

    private static async Task ShouldBeRefusedAsync(Func<Task> work)
    {
        await Should.ThrowAsync<DbUpdateException>(work);
    }

    private Task<TEntity> InsertAsync<TEntity>(TEntity entity)
        where TEntity : class, IEntity<int>
    {
        return InUnitOfWorkAsync(() => Resolve<IRepository<TEntity>>().InsertAsync(entity));
    }

    private Task<DoctorApplicationStatusHistory> InsertAsync(DoctorApplicationStatusHistory entity)
    {
        return InsertLongAsync(entity);
    }

    private Task<DoctorProfileChange> InsertAsync(DoctorProfileChange entity)
    {
        return InsertLongAsync(entity);
    }

    private Task<DocumentExpiryReminder> InsertAsync(DocumentExpiryReminder entity)
    {
        return InsertLongAsync(entity);
    }

    private Task<TEntity> InsertLongAsync<TEntity>(TEntity entity)
        where TEntity : class, IEntity<long>
    {
        return InUnitOfWorkAsync(() => Resolve<IRepository<TEntity, long>>().InsertAsync(entity));
    }

    private async Task<DoctorDocument> CreateDocumentAsync(
        int doctorId, DocumentType type = DocumentType.PracticeLicense, Guid? fileId = null)
    {
        return await InsertLongAsync(new DoctorDocument
        {
            DoctorId = doctorId, Type = type, FileId = fileId ?? await CreateFileAsync(),
            ExpiryDate = new DateOnly(2030, 1, 1)
        });
    }

    private Task<Guid> CreateFileAsync()
    {
        return InUnitOfWorkAsync(() => Resolve<IRepository<StoredFile, Guid>>().InsertAndGetIdAsync(new StoredFile
        {
            Id = Guid.NewGuid(),
            Category = FileCategory.DoctorDocument,
            ContentType = "application/pdf",
            Size = 1,
            Sha256 = new string('0', StoredFile.Sha256Length),
            StoragePath = Guid.NewGuid().ToString("N")
        }));
    }

    private Task ChangeAsync(long documentId, DocumentStatus status)
    {
        return InUnitOfWorkAsync(async () =>
        {
            var document = await Resolve<IRepository<DoctorDocument, long>>().GetAsync(documentId);
            using (Resolve<IAbpSession>().Use(null, 1))
            {
                Resolve<DoctorStatusManager>().Change(document, status, "Reason");
            }
        });
    }

    private Task ChangeAsync(int applicationId, ApplicationStatus status)
    {
        return InUnitOfWorkAsync(async () =>
        {
            var application = await Resolve<IRepository<DoctorApplication>>().GetAsync(applicationId);
            await Resolve<DoctorStatusManager>().ChangeAsync(application, status, "Reason");
        });
    }

    private async Task<Doctor> CreateDoctorAsync(Action<Doctor> change = null)
    {
        var name = "d" + Guid.NewGuid().ToString("N");
        var userId = await InUnitOfWorkAsync(() => Resolve<IRepository<User, long>>().InsertAndGetIdAsync(new User
        {
            UserName = name,
            NormalizedUserName = name.ToUpperInvariant(),
            Name = "Test",
            Surname = "Doctor",
            EmailAddress = name + "@test.invalid",
            NormalizedEmailAddress = (name + "@test.invalid").ToUpperInvariant(),
            Password = "not-used"
        }));
        var specialty = await InsertAsync(new Specialty { NameAr = name, NameEn = name, NormalizedName = name });

        var doctor = new Doctor
        {
            UserId = userId, Slug = name, FullName = name, NormalizedName = name, SpecialtyId = specialty.Id
        };
        change?.Invoke(doctor);

        return await InsertAsync(doctor);
    }
}

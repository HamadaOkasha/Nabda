using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.EntityFrameworkCore;
using Abp.Localization;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Users;
using Nabda.Doctors;
using Nabda.EntityFrameworkCore;
using Nabda.Specialties;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

public class DoctorApplication_Tests : NabdaSqlTestBase, IAsyncLifetime
{
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n%%EOF");
    private static readonly DateOnly NextYear = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(1);

    private int _specialtyId;

    public DoctorApplication_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
    }

    private DoctorApplicationManager Applications => Resolve<DoctorApplicationManager>();

    private DoctorDocumentManager Documents => Resolve<DoctorDocumentManager>();

    public async Task InitializeAsync()
    {
        var name = Guid.NewGuid().ToString("N");
        _specialtyId = await InUnitOfWorkAsync(() => Resolve<IRepository<Specialty>>().InsertAndGetIdAsync(
            new Specialty { NameAr = name, NameEn = name, NormalizedName = name }));

        await InUnitOfWorkAsync(async () =>
        {
            var context = await ContextAsync();

            // The test database is not seeded, and localization needs a language.
            if (!await context.Languages.AnyAsync(l => l.TenantId == null))
            {
                context.Languages.Add(new ApplicationLanguage(null, "en", "English"));
                context.Languages.Add(new ApplicationLanguage(null, "ar", "Arabic"));
                await context.SaveChangesAsync();
            }
        });
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Publishing_Should_Be_Refused_Until_Nothing_Is_Missing()
    {
        var userId = await CreateDoctorAsync();

        (await Applications.RequestPublishAsync(userId)).ShouldBe(new[]
        {
            PublishRequirement.PracticeLicense, PublishRequirement.SyndicateCard,
            PublishRequirement.GraduationCertificate, PublishRequirement.DataProcessingAgreement
        });

        await UploadAsync(userId, DocumentType.PracticeLicense, "ab-١٢٣");
        await UploadAsync(userId, DocumentType.SyndicateCard, "S-9");
        await UploadAsync(userId, DocumentType.GraduationCertificate);
        await Applications.AcceptAgreementAsync(userId, DataProcessingAgreement.CurrentVersion);
        // An older text does not count.
        await ChangeApplicationAsync(userId, a => a.AgreementVersion = "older");
        (await Applications.RequestPublishAsync(userId))
            .ShouldBe(new[] { PublishRequirement.DataProcessingAgreement });
        (await DoctorAsync(userId)).LicenseNumber.ShouldBeNull();

        await Applications.AcceptAgreementAsync(userId, DataProcessingAgreement.CurrentVersion);

        // Nor does a licence that has expired since it was uploaded.
        await ChangeLicenseExpiryAsync(userId, new DateOnly(2020, 1, 1));
        (await Applications.RequestPublishAsync(userId)).ShouldBe(new[] { PublishRequirement.PracticeLicense });
        await ChangeLicenseExpiryAsync(userId, NextYear);

        // Nor without a published and active branch (PHASE 5 gives the real answer).
        var branches = Resolve<FakeBranches>();
        branches.HasBranch = false;
        try
        {
            (await Applications.RequestPublishAsync(userId)).ShouldBe(new[] { PublishRequirement.PublishedBranch });
        }
        finally
        {
            branches.HasBranch = true;
        }

        (await Applications.RequestPublishAsync(userId)).ShouldBeEmpty();

        var doctor = await DoctorAsync(userId);
        doctor.LicenseNumber.ShouldBe("AB123");
        doctor.SyndicateNumber.ShouldBe("S-9");
        (await StatusAsync(userId)).ShouldBe(ApplicationStatus.LicenseReview);

        // Nothing can be changed while it is reviewed.
        await ShouldBeRefusedAsync(() => UploadAsync(userId, DocumentType.SpecialtyCertificate),
            "ApplicationUnderReview");
        await ShouldBeRefusedAsync(() => Applications.RequestPublishAsync(userId), "ApplicationUnderReview");
    }

    [Fact]
    public async Task Rejection_Should_Give_Up_The_Licence_Number_Until_The_Next_Request()
    {
        var userId = await ReadyDoctorAsync("7001");
        await Applications.RequestPublishAsync(userId);

        await InUnitOfWorkAsync(async () =>
        {
            var (_, application) = await Applications.GetAsync(userId);
            var tracked = await Resolve<IRepository<DoctorApplication>>().GetAsync(application.Id);
            await Resolve<DoctorStatusManager>().ChangeAsync(tracked, ApplicationStatus.LicenseRejected, "Unclear");
        });

        (await DoctorAsync(userId)).LicenseNumber.ShouldBeNull();
        var other = await ReadyDoctorAsync("7001");
        (await Applications.RequestPublishAsync(other)).ShouldBeEmpty();
        await ShouldBeRefusedAsync(() => Applications.RequestPublishAsync(userId), "LicenseNumberTaken");
    }

    [Fact]
    public async Task Parallel_Claims_Of_One_Licence_Should_Give_It_To_One_Doctor()
    {
        for (var round = 0; round < 3; round++)
        {
            var number = "80" + round;
            var doctors = new List<long>();
            for (var i = 0; i < 4; i++)
            {
                doctors.Add(await ReadyDoctorAsync(number));
            }

            var outcomes = await Task.WhenAll(doctors.Select(userId => Task.Run(async () =>
            {
                try
                {
                    (await Applications.RequestPublishAsync(userId)).ShouldBeEmpty();
                    return null;
                }
                catch (UserFriendlyException exception)
                {
                    return exception.Message;
                }
            })));

            outcomes.Count(m => m == null).ShouldBe(1);
            outcomes.Where(m => m != null).ShouldAllBe(m => m == Text("LicenseNumberTaken"));
            (await InUnitOfWorkAsync(async () =>
                await (await ContextAsync()).Doctors.CountAsync(d => d.LicenseNumber == number))).ShouldBe(1);
        }
    }

    [Fact]
    public async Task The_Unique_Index_On_Licence_Numbers_Should_Be_Recognised()
    {
        var first = await CreateDoctorAsync();
        var second = await CreateDoctorAsync();
        await ChangeDoctorAsync(first, d => d.LicenseNumber = "9001");

        var exception = await Should.ThrowAsync<DbUpdateException>(
            () => ChangeDoctorAsync(second, d => d.LicenseNumber = "9001"));

        LicenseNumbers.IsTaken(exception).ShouldBeTrue();
        LicenseNumbers.IsTaken(new DbUpdateException("other", new Exception("another index"))).ShouldBeFalse();
    }

    [Fact]
    public async Task A_New_Upload_Should_Replace_The_Waiting_Document_And_Keep_The_Accepted_One()
    {
        var userId = await CreateDoctorAsync();
        var first = await UploadAsync(userId, DocumentType.PracticeLicense, "1");
        await InUnitOfWorkAsync(async () =>
        {
            var documents = Resolve<IRepository<DoctorDocument, long>>();
            using (Resolve<Abp.Runtime.Session.IAbpSession>().Use(null, userId))
            {
                Resolve<DoctorStatusManager>().Change(await documents.GetAsync(first.Id), DocumentStatus.Accepted);
            }
        });

        var second = await UploadAsync(userId, DocumentType.PracticeLicense, "2");
        var third = await UploadAsync(userId, DocumentType.PracticeLicense, "3");

        var all = await AllDocumentsAsync(userId);
        all.Select(d => (d.Id, d.Status)).ShouldBe(new[]
        {
            (first.Id, DocumentStatus.Accepted),
            (second.Id, DocumentStatus.Superseded),
            (third.Id, DocumentStatus.Pending)
        });
    }

    [Fact]
    public async Task Parallel_Uploads_Should_Leave_One_Waiting_Document()
    {
        var userId = await CreateDoctorAsync();

        await Task.WhenAll(Enumerable.Range(0, 6).Select(i =>
            Task.Run(() => UploadAsync(userId, DocumentType.SyndicateCard, i.ToString()))));

        var all = await AllDocumentsAsync(userId);
        all.Count.ShouldBe(6);
        all.Count(d => d.Status == DocumentStatus.Pending).ShouldBe(1);
        all.Count(d => d.Status == DocumentStatus.Superseded).ShouldBe(5);
    }

    [Fact]
    public async Task Bad_Uploads_Should_Be_Refused()
    {
        var userId = await CreateDoctorAsync();

        await ShouldBeRefusedAsync(() => UploadAsync(userId, DocumentType.PracticeLicense, " - "),
            "DocumentNumberRequired");
        await ShouldBeRefusedAsync(
            () => Documents.UploadAsync(userId, DocumentType.SyndicateCard, new MemoryStream(Pdf), "1", null),
            "DocumentExpiryDateRequired");
        await ShouldBeRefusedAsync(
            () => Documents.UploadAsync(
                userId, DocumentType.SyndicateCard, new MemoryStream(Pdf), "1", new DateOnly(2020, 1, 1)),
            "DocumentAlreadyExpired");
        await ShouldBeRefusedAsync(() => UploadAsync(userId, (DocumentType)99), "DocumentTypeRequired");

        (await AllDocumentsAsync(userId)).ShouldBeEmpty();
    }

    private async Task<long> CreateDoctorAsync()
    {
        var name = "d." + RandomNumberGenerator.GetInt32(int.MaxValue) + Guid.NewGuid().ToString("N");
        var userId = await InUnitOfWorkAsync(() => Resolve<IRepository<User, long>>().InsertAndGetIdAsync(new User
        {
            UserType = UserType.Applicant,
            UserName = name,
            NormalizedUserName = name.ToUpperInvariant(),
            Name = "Test",
            Surname = "Doctor",
            EmailAddress = name + "@test.invalid",
            NormalizedEmailAddress = (name + "@test.invalid").ToUpperInvariant(),
            Password = "not-used"
        }));

        await InUnitOfWorkAsync(async () =>
        {
            var doctorId = await Resolve<IRepository<Doctor>>().InsertAndGetIdAsync(new Doctor
            {
                UserId = userId,
                Slug = name.Substring(name.Length - 32),
                FullName = "Mona Adel",
                NormalizedName = "mona adel",
                SpecialtyId = _specialtyId
            });
            await Resolve<IRepository<DoctorApplication>>().InsertAsync(new DoctorApplication { DoctorId = doctorId });
        });

        return userId;
    }

    /// <summary>A doctor with everything that publishing needs.</summary>
    private async Task<long> ReadyDoctorAsync(string licenseNumber)
    {
        var userId = await CreateDoctorAsync();
        await UploadAsync(userId, DocumentType.PracticeLicense, licenseNumber);
        await UploadAsync(userId, DocumentType.SyndicateCard, "1");
        await UploadAsync(userId, DocumentType.GraduationCertificate);
        await Applications.AcceptAgreementAsync(userId, DataProcessingAgreement.CurrentVersion);

        return userId;
    }

    private Task<DoctorDocument> UploadAsync(long userId, DocumentType type, string number = null)
    {
        return Documents.UploadAsync(userId, type, new MemoryStream(Pdf), number,
            DoctorDocument.NeedsNumberAndExpiry(type) ? NextYear : null);
    }

    private async Task<Doctor> DoctorAsync(long userId)
    {
        return (await Applications.GetAsync(userId)).Doctor;
    }

    private async Task<ApplicationStatus> StatusAsync(long userId)
    {
        return (await Applications.GetAsync(userId)).Application.Status;
    }

    private Task ChangeDoctorAsync(long userId, Action<Doctor> change)
    {
        return InUnitOfWorkAsync(async () =>
            change(await Resolve<IRepository<Doctor>>().SingleAsync(d => d.UserId == userId)));
    }

    private async Task ChangeApplicationAsync(long userId, Action<DoctorApplication> change)
    {
        var doctorId = (await DoctorAsync(userId)).Id;
        await InUnitOfWorkAsync(async () =>
            change(await Resolve<IRepository<DoctorApplication>>().SingleAsync(a => a.DoctorId == doctorId)));
    }

    private async Task ChangeLicenseExpiryAsync(long userId, DateOnly date)
    {
        var doctorId = (await DoctorAsync(userId)).Id;
        await InUnitOfWorkAsync(async () => (await Resolve<IRepository<DoctorDocument, long>>()
            .SingleAsync(d => d.DoctorId == doctorId && d.Type == DocumentType.PracticeLicense)).ExpiryDate = date);
    }

    private async Task<List<DoctorDocument>> AllDocumentsAsync(long userId)
    {
        var doctorId = (await DoctorAsync(userId)).Id;
        return await InUnitOfWorkAsync(async () => await (await ContextAsync()).DoctorDocuments
            .Where(d => d.DoctorId == doctorId).OrderBy(d => d.Id).ToListAsync());
    }

    private async Task ShouldBeRefusedAsync(Func<Task> work, string textName)
    {
        var exception = await Should.ThrowAsync<UserFriendlyException>(work);
        exception.Message.ShouldBe(Text(textName));
    }

    private string Text(string name)
    {
        return Resolve<ILocalizationManager>().GetString(NabdaConsts.LocalizationSourceName, name);
    }

    private Task<NabdaDbContext> ContextAsync()
    {
        return Resolve<IDbContextProvider<NabdaDbContext>>().GetDbContextAsync();
    }
}

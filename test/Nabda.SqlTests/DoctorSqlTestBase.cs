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

/// <summary>Doctors who register, with their documents.</summary>
public abstract class DoctorSqlTestBase : NabdaSqlTestBase, IAsyncLifetime
{
    protected static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n%%EOF");
    protected static readonly DateOnly NextYear = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(1);

    private int _specialtyId;

    protected DoctorSqlTestBase(SqlTestFixture fixture)
        : base(fixture)
    {
    }

    protected DoctorApplicationManager Applications => Resolve<DoctorApplicationManager>();

    protected DoctorDocumentManager Documents => Resolve<DoctorDocumentManager>();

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

    protected async Task<long> CreateDoctorAsync()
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
    protected async Task<long> ReadyDoctorAsync(string licenseNumber)
    {
        var userId = await CreateDoctorAsync();
        await UploadAsync(userId, DocumentType.PracticeLicense, licenseNumber);
        await UploadAsync(userId, DocumentType.SyndicateCard, "1");
        await UploadAsync(userId, DocumentType.GraduationCertificate);
        await Applications.AcceptAgreementAsync(userId, DataProcessingAgreement.CurrentVersion);

        return userId;
    }

    protected Task<DoctorDocument> UploadAsync(long userId, DocumentType type, string number = null)
    {
        return Documents.UploadAsync(userId, type, new MemoryStream(Pdf), number,
            DoctorDocument.NeedsNumberAndExpiry(type) ? NextYear : null);
    }

    protected async Task<Doctor> DoctorAsync(long userId)
    {
        return (await Applications.GetAsync(userId)).Doctor;
    }

    protected async Task<ApplicationStatus> StatusAsync(long userId)
    {
        return (await Applications.GetAsync(userId)).Application.Status;
    }

    protected Task ChangeDoctorAsync(long userId, Action<Doctor> change)
    {
        return InUnitOfWorkAsync(async () =>
            change(await Resolve<IRepository<Doctor>>().SingleAsync(d => d.UserId == userId)));
    }

    protected async Task ChangeApplicationAsync(long userId, Action<DoctorApplication> change)
    {
        var doctorId = (await DoctorAsync(userId)).Id;
        await InUnitOfWorkAsync(async () =>
            change(await Resolve<IRepository<DoctorApplication>>().SingleAsync(a => a.DoctorId == doctorId)));
    }

    protected async Task ChangeLicenseExpiryAsync(long userId, DateOnly date)
    {
        var doctorId = (await DoctorAsync(userId)).Id;
        await InUnitOfWorkAsync(async () => (await Resolve<IRepository<DoctorDocument, long>>()
            .SingleAsync(d => d.DoctorId == doctorId && d.Type == DocumentType.PracticeLicense)).ExpiryDate = date);
    }

    protected async Task<List<DoctorDocument>> AllDocumentsAsync(long userId)
    {
        var doctorId = (await DoctorAsync(userId)).Id;
        return await InUnitOfWorkAsync(async () => await (await ContextAsync()).DoctorDocuments
            .Where(d => d.DoctorId == doctorId).OrderBy(d => d.Id).ToListAsync());
    }

    protected async Task ShouldBeRefusedAsync(Func<Task> work, string textName)
    {
        var exception = await Should.ThrowAsync<UserFriendlyException>(work);
        exception.Message.ShouldBe(Text(textName));
    }

    protected string Text(string name)
    {
        return Resolve<ILocalizationManager>().GetString(NabdaConsts.LocalizationSourceName, name);
    }

    protected Task<NabdaDbContext> ContextAsync()
    {
        return Resolve<IDbContextProvider<NabdaDbContext>>().GetDbContextAsync();
    }
}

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

public class DoctorApplication_Tests : DoctorSqlTestBase
{
    public DoctorApplication_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
    }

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
}

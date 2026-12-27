using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.Runtime.Session;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Users;
using Nabda.Doctors;
using Nabda.Outbox;
using Nabda.Timing;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

public class DoctorReview_Tests : DoctorSqlTestBase
{
    private const long ReviewerId = 987654;

    private static int _number;

    public DoctorReview_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
    }

    private DoctorReviewManager Reviews => Resolve<DoctorReviewManager>();

    private DoctorProfileChangeManager Changes => Resolve<DoctorProfileChangeManager>();

    private static DateOnly Today => EgyptTime.Today(DateTime.UtcNow);

    [Fact]
    public async Task Accepting_Should_Accept_The_Documents_Publish_And_Tell_The_Doctor_Once()
    {
        var userId = await SentDoctorAsync();
        var application = await ApplicationAsync(userId);

        // Two reviewers press the button together
        var errors = await ParallelAsync(2, _ => ErrorAsync(() => AsReviewerAsync(
            () => Reviews.AcceptAsync(application.Id, application.RowVersion))));

        errors.Count(e => e == null).ShouldBe(1);
        errors.Single(e => e != null).ShouldBe(Text("ReviewHasChanged"));
        (await StatusAsync(userId)).ShouldBe(ApplicationStatus.Published);
        var documents = await AllDocumentsAsync(userId);
        documents.ShouldAllBe(d => d.Status == DocumentStatus.Accepted && d.ReviewedBy == ReviewerId);
        (await MessagesAsync(userId)).ShouldBe(new[] { DoctorMessage.LicenseAccepted });
        // The final approval comes only after payment
        (await DoctorAsync(userId)).VerificationStatus.ShouldBe(VerificationStatus.Pending);
    }

    [Fact]
    public async Task Accepting_Should_Be_Refused_When_Something_Is_Missing_By_Then()
    {
        var userId = await SentDoctorAsync();
        await ChangeLicenseExpiryAsync(userId, Today.AddDays(-1));
        var application = await ApplicationAsync(userId);

        await ShouldBeRefusedAsync(
            () => AsReviewerAsync(() => Reviews.AcceptAsync(application.Id, application.RowVersion)),
            "ReviewRequirementsMissing");

        (await StatusAsync(userId)).ShouldBe(ApplicationStatus.LicenseReview);
        (await MessagesAsync(userId)).ShouldBeEmpty();

        // The last day is still valid, but a branch that has closed counts
        await ChangeLicenseExpiryAsync(userId, Today);
        var branches = Resolve<FakeBranches>();
        branches.HasBranch = false;
        try
        {
            await ShouldBeRefusedAsync(
                () => AsReviewerAsync(() => Reviews.AcceptAsync(application.Id, application.RowVersion)),
                "ReviewRequirementsMissing");
        }
        finally
        {
            branches.HasBranch = true;
        }

        await AsReviewerAsync(() => Reviews.AcceptAsync(application.Id, application.RowVersion));
    }

    [Fact]
    public async Task A_Rejection_Should_Give_The_Reason_And_Let_The_Doctor_Send_Again()
    {
        var userId = await SentDoctorAsync();
        var seen = await ApplicationAsync(userId);
        var license = (await AllDocumentsAsync(userId)).Single(d => d.Type == DocumentType.PracticeLicense);

        await ShouldBeRefusedAsync(
            () => AsReviewerAsync(() => Reviews.RejectAsync(seen.Id, seen.RowVersion, " ", new[] { license.Id })),
            "RejectReasonRequired");
        await AsReviewerAsync(() => Reviews.RejectAsync(seen.Id, seen.RowVersion, "The photo is dark", new[] { license.Id }));

        var application = await ApplicationAsync(userId);
        application.Status.ShouldBe(ApplicationStatus.LicenseRejected);
        application.RejectReason.ShouldBe("The photo is dark");
        var documents = await AllDocumentsAsync(userId);
        documents.Single(d => d.Id == license.Id).RejectReason.ShouldBe("The photo is dark");
        documents.Where(d => d.Id != license.Id).ShouldAllBe(d => d.Status == DocumentStatus.Pending);
        (await MessagesAsync(userId)).ShouldBe(new[] { DoctorMessage.LicenseRejected });

        // Only the rejected document is uploaded again
        (await Applications.RequestPublishAsync(userId)).ShouldBe(new[] { PublishRequirement.PracticeLicense });
        await UploadAsync(userId, DocumentType.PracticeLicense, NewNumber());
        (await Applications.RequestPublishAsync(userId)).ShouldBeEmpty();

        // A reviewer whose page is still the old one has not seen the new document
        await ShouldBeRefusedAsync(
            () => AsReviewerAsync(() => Reviews.AcceptAsync(seen.Id, seen.RowVersion)), "ReviewHasChanged");
        application = await ApplicationAsync(userId);
        await AsReviewerAsync(() => Reviews.AcceptAsync(application.Id, application.RowVersion));
        (await StatusAsync(userId)).ShouldBe(ApplicationStatus.Published);
    }

    [Fact]
    public async Task A_Rejection_Should_Not_Reach_The_Document_Of_Another_Doctor()
    {
        var userId = await SentDoctorAsync();
        var other = await SentDoctorAsync();
        var application = await ApplicationAsync(userId);
        var foreign = (await AllDocumentsAsync(other)).First();

        await Should.ThrowAsync<Abp.Domain.Entities.EntityNotFoundException>(() => AsReviewerAsync(
            () => Reviews.RejectAsync(application.Id, application.RowVersion, "Unclear", new[] { foreign.Id })));

        (await StatusAsync(userId)).ShouldBe(ApplicationStatus.LicenseReview);
        (await AllDocumentsAsync(other)).ShouldAllBe(d => d.Status == DocumentStatus.Pending);
    }

    [Fact]
    public async Task A_Renewal_Should_Replace_The_Expired_Document_And_Open_Bookings_Again()
    {
        var userId = await PublishedDoctorAsync();
        await ChangeDoctorAsync(userId, d => d.FinalApprovedAt = DateTime.UtcNow);
        await ChangeLicenseExpiryAsync(userId, Today.AddDays(-1));
        await RunExpiryAsync();
        (await DoctorAsync(userId)).VerificationStatus.ShouldBe(VerificationStatus.RequiresUpdate);
        var old = (await AllDocumentsAsync(userId)).Single(d => d.Type == DocumentType.PracticeLicense);

        var unclear = await UploadAsync(userId, DocumentType.PracticeLicense, NewNumber());
        await AsReviewerAsync(() => Reviews.RejectDocumentAsync(unclear.Id, "Unclear"));
        (await DoctorAsync(userId)).VerificationStatus.ShouldBe(VerificationStatus.RequiresUpdate);

        // Another document does not end it
        var card = await UploadAsync(userId, DocumentType.SyndicateCard, "C-2");
        await AsReviewerAsync(() => Reviews.AcceptDocumentAsync(card.Id));
        (await DoctorAsync(userId)).VerificationStatus.ShouldBe(VerificationStatus.RequiresUpdate);

        var number = NewNumber();
        var renewal = await UploadAsync(userId, DocumentType.PracticeLicense, number);
        await AsReviewerAsync(() => Reviews.AcceptDocumentAsync(renewal.Id));

        var doctor = await DoctorAsync(userId);
        doctor.VerificationStatus.ShouldBe(VerificationStatus.Approved);
        doctor.LicenseNumber.ShouldBe(number);
        doctor.SyndicateNumber.ShouldBe("C-2");
        var documents = await AllDocumentsAsync(userId);
        documents.Single(d => d.Id == old.Id).Status.ShouldBe(DocumentStatus.Superseded);
        documents.Single(d => d.Id == renewal.Id).Status.ShouldBe(DocumentStatus.Accepted);
        await ShouldBeRefusedAsync(() => AsReviewerAsync(() => Reviews.AcceptDocumentAsync(renewal.Id)),
            "DoctorDocumentStatusChangeNotAllowed");
    }

    [Fact]
    public async Task Documents_Of_An_Application_Should_Not_Be_Reviewed_Alone()
    {
        var userId = await SentDoctorAsync();
        var document = (await AllDocumentsAsync(userId)).First();

        await ShouldBeRefusedAsync(() => AsReviewerAsync(() => Reviews.AcceptDocumentAsync(document.Id)),
            "DoctorDocumentStatusChangeNotAllowed");
    }

    [Fact]
    public async Task A_Published_Page_Should_Keep_Its_Values_Until_The_Change_Is_Accepted()
    {
        var userId = await PublishedDoctorAsync();
        await ChangeDoctorAsync(userId, d => d.FinalApprovedAt = DateTime.UtcNow);
        var number = NewNumber();

        await ShouldBeRefusedAsync(() => Changes.RequestAsync(userId, new ProfileChangeRequest(null, null, null, null)),
            "ProfileChangeEmpty");
        await Changes.RequestAsync(userId, new ProfileChangeRequest("Mona Adel Samir", null, null, null));
        var seen = await ChangeAsync(userId);
        // The second request takes the place of the first
        await Changes.RequestAsync(userId, new ProfileChangeRequest("Mona Samir", null, DoctorTitle.Consultant, number));

        var doctor = await DoctorAsync(userId);
        doctor.FullName.ShouldBe("Mona Adel");
        doctor.LicenseNumber.ShouldNotBe(number);

        await ShouldBeRefusedAsync(
            () => AsReviewerAsync(() => Reviews.AcceptProfileChangeAsync(seen.Id, seen.RowVersion)), "ReviewHasChanged");
        var change = await ChangeAsync(userId);
        change.Id.ShouldBe(seen.Id);
        await AsReviewerAsync(() => Reviews.AcceptProfileChangeAsync(change.Id, change.RowVersion));

        doctor = await DoctorAsync(userId);
        doctor.FullName.ShouldBe("Mona Samir");
        doctor.NormalizedName.ShouldNotBe("mona adel");
        doctor.ApprovedTitle.ShouldBe(DoctorTitle.Consultant);
        doctor.LicenseNumber.ShouldBe(number);
        (await MessagesAsync(userId)).ShouldBe(new[] { DoctorMessage.LicenseAccepted, DoctorMessage.ProfileChangeAccepted });
    }

    [Fact]
    public async Task A_Rejected_Or_Cancelled_Change_Should_Change_Nothing()
    {
        var userId = await PublishedDoctorAsync();
        await Changes.RequestAsync(userId, new ProfileChangeRequest("Someone Else", null, null, null));
        var change = await ChangeAsync(userId);

        await AsReviewerAsync(() => Reviews.RejectProfileChangeAsync(change.Id, change.RowVersion, "Not your name"));

        (await DoctorAsync(userId)).FullName.ShouldBe("Mona Adel");
        (await ChangeAsync(userId)).RejectReason.ShouldBe("Not your name");

        await Changes.RequestAsync(userId, new ProfileChangeRequest("Mona Samir", null, null, null));
        var cancelled = await ChangeAsync(userId);
        await Changes.CancelAsync(userId);
        (await ChangeAsync(userId)).Id.ShouldBe(change.Id);
        await Should.ThrowAsync<Abp.Domain.Entities.EntityNotFoundException>(
            () => AsReviewerAsync(() => Reviews.AcceptProfileChangeAsync(cancelled.Id, cancelled.RowVersion)));
    }

    [Fact]
    public async Task A_Draft_Should_Be_Changed_Directly()
    {
        var userId = await CreateDoctorAsync();

        await ShouldBeRefusedAsync(
            () => Changes.RequestAsync(userId, new ProfileChangeRequest("Mona Samir", null, null, null)),
            "ProfileChangeNotNeeded");
    }

    [Fact]
    public async Task A_Requested_Licence_Number_Should_Be_Kept_From_Other_Doctors()
    {
        var number = NewNumber();
        var first = await PublishedDoctorAsync();
        var second = await PublishedDoctorAsync();
        var newcomer = await ReadyDoctorAsync(number);

        var errors = await ParallelAsync(2, i => ErrorAsync(() => Changes.RequestAsync(
            i == 0 ? first : second, new ProfileChangeRequest(null, null, null, number))));

        errors.Count(e => e == null).ShouldBe(1);
        errors.Single(e => e != null).ShouldBe(Text("LicenseNumberTaken"));
        await ShouldBeRefusedAsync(() => Applications.RequestPublishAsync(newcomer), "LicenseNumberTaken");
    }

    [Theory]
    [InlineData(61, null)]
    [InlineData(60, ExpiryThreshold.SixtyDays)]
    [InlineData(31, ExpiryThreshold.SixtyDays)]
    [InlineData(30, ExpiryThreshold.ThirtyDays)]
    [InlineData(8, ExpiryThreshold.ThirtyDays)]
    [InlineData(7, ExpiryThreshold.SevenDays)]
    [InlineData(0, ExpiryThreshold.SevenDays)]
    [InlineData(-1, ExpiryThreshold.Expired)]
    public void The_Nearest_Threshold_Should_Count(int daysLeft, ExpiryThreshold? expected)
    {
        DocumentExpiryManager.GetThreshold(Today.AddDays(daysLeft), Today).ShouldBe(expected);
    }

    [Fact]
    public async Task Each_Reminder_Should_Be_Sent_Once_Also_From_Two_Servers()
    {
        var userId = await PublishedDoctorAsync();

        // After weeks without a run, only the nearest reminder is sent
        foreach (var daysLeft in new[] { 20, 5, -1 })
        {
            await ChangeLicenseExpiryAsync(userId, Today.AddDays(daysLeft));
            await ParallelAsync(3, async _ =>
            {
                await RunExpiryAsync();
                return true;
            });
        }

        await RunExpiryAsync();
        (await MessagesAsync(userId)).ShouldBe(new[]
        {
            DoctorMessage.LicenseAccepted, DoctorMessage.DocumentExpiring, DoctorMessage.DocumentExpiring,
            DoctorMessage.DocumentExpired
        });
        (await DoctorAsync(userId)).VerificationStatus.ShouldBe(VerificationStatus.RequiresUpdate);
        // The page stays published, and the bookings that exist stay
        (await StatusAsync(userId)).ShouldBe(ApplicationStatus.Published);
    }

    [Fact]
    public async Task A_Doctor_Whose_Renewal_Waits_Should_Not_Be_Reminded_Until_It_Expires()
    {
        var userId = await PublishedDoctorAsync();
        await ChangeLicenseExpiryAsync(userId, Today.AddDays(5));
        var renewal = await UploadAsync(userId, DocumentType.PracticeLicense, NewNumber());

        await RunExpiryAsync();
        (await MessagesAsync(userId)).ShouldBe(new[] { DoctorMessage.LicenseAccepted });

        // Rejected, so the doctor must act again
        await AsReviewerAsync(() => Reviews.RejectDocumentAsync(renewal.Id, "Unclear"));
        await RunExpiryAsync();
        await RunExpiryAsync();
        (await MessagesAsync(userId)).ShouldBe(new[]
        {
            DoctorMessage.LicenseAccepted, DoctorMessage.DocumentRejected, DoctorMessage.DocumentExpiring
        });
    }

    [Fact]
    public async Task A_Renewal_With_The_Number_Of_Another_Doctor_Should_Leave_The_Old_One_In_Force()
    {
        var number = NewNumber();
        var other = await ReadyDoctorAsync(number);
        (await Applications.RequestPublishAsync(other)).ShouldBeEmpty();
        var userId = await PublishedDoctorAsync();
        var old = (await AllDocumentsAsync(userId)).Single(d => d.Type == DocumentType.PracticeLicense);
        var renewal = await UploadAsync(userId, DocumentType.PracticeLicense, number);

        await ShouldBeRefusedAsync(
            () => AsReviewerAsync(() => Reviews.AcceptDocumentAsync(renewal.Id)), "LicenseNumberTaken");

        var documents = await AllDocumentsAsync(userId);
        documents.Single(d => d.Id == old.Id).Status.ShouldBe(DocumentStatus.Accepted);
        documents.Single(d => d.Id == renewal.Id).Status.ShouldBe(DocumentStatus.Pending);
    }

    [Fact]
    public async Task A_Renewal_That_Expired_While_It_Waited_Should_Be_Refused()
    {
        var userId = await PublishedDoctorAsync();
        var renewal = await UploadAsync(userId, DocumentType.SyndicateCard, "C-3");
        await InUnitOfWorkAsync(async () => (await Resolve<IRepository<DoctorDocument, long>>().GetAsync(renewal.Id))
            .ExpiryDate = Today.AddDays(-1));

        await ShouldBeRefusedAsync(
            () => AsReviewerAsync(() => Reviews.AcceptDocumentAsync(renewal.Id)), "DocumentAlreadyExpired");
    }

    [Fact]
    public async Task Accepting_And_Rejecting_Together_Should_Keep_One_Decision()
    {
        for (var round = 0; round < 3; round++)
        {
            var userId = await SentDoctorAsync();
            var application = await ApplicationAsync(userId);

            var errors = await ParallelAsync(2, i => ErrorAsync(() => AsReviewerAsync(() => i == 0
                ? Reviews.AcceptAsync(application.Id, application.RowVersion)
                : Reviews.RejectAsync(application.Id, application.RowVersion, "Unclear", Array.Empty<long>()))));

            errors.Single(e => e != null).ShouldBe(Text("ReviewHasChanged"));
            (await MessagesAsync(userId)).Count.ShouldBe(1);
            (await StatusAsync(userId)).ShouldBe(
                errors[0] == null ? ApplicationStatus.Published : ApplicationStatus.LicenseRejected);
        }
    }

    [Fact]
    public async Task A_Title_Should_Be_Compared_With_The_One_That_Is_Shown()
    {
        var userId = await PublishedDoctorAsync();
        await ChangeDoctorAsync(userId, d =>
        {
            d.RequestedTitle = DoctorTitle.Consultant;
            d.ApprovedTitle = DoctorTitle.Specialist;
            d.FinalApprovedAt = DateTime.UtcNow;
        });

        await Changes.RequestAsync(userId, new ProfileChangeRequest(null, null, DoctorTitle.Consultant, null));

        (await ChangeAsync(userId)).NewTitle.ShouldBe(DoctorTitle.Consultant);
    }

    [Fact]
    public async Task The_Message_Should_Name_The_Document_And_The_Day()
    {
        var userId = await PublishedDoctorAsync();
        var phone = "+2010" + Random.Shared.Next(10000000, 99999999);
        await InUnitOfWorkAsync(async () =>
            (await Resolve<IRepository<User, long>>().GetAsync(userId)).PhoneNumber = phone);
        var date = Today.AddDays(5);
        await ChangeLicenseExpiryAsync(userId, date);
        await RunExpiryAsync();
        var message = (await OutboxAsync(userId)).Last();

        var whatsApp = Resolve<WhatsAppScript>();
        var sms = Resolve<SmsScript>();
        whatsApp.Reset();
        sms.Reset();
        try
        {
            for (var attempt = 0; attempt < 2; attempt++)
            {
                // As the outbox does: a message is never sent inside a transaction
                using var unitOfWork = Resolve<IUnitOfWorkManager>().Begin(new UnitOfWorkOptions
                {
                    Scope = System.Transactions.TransactionScopeOption.RequiresNew, IsTransactional = false
                });
                await Resolve<DoctorNotification>().HandleAsync(message.Id, message.PayloadJson, default);
                await unitOfWork.CompleteAsync();
            }

            var sent = whatsApp.Sent.Concat(sms.Sent).Single();
            sent.Recipient.ShouldBe(phone);
            sent.Body.ShouldContain(date.ToString("yyyy-MM-dd"));
            sent.Body.ShouldNotContain("{");
            sent.Body.ShouldNotContain("[");
        }
        finally
        {
            whatsApp.Reset();
            sms.Reset();
        }
    }

    private static string NewNumber()
    {
        return "55" + System.Threading.Interlocked.Increment(ref _number).ToString("D5");
    }

    private async Task<long> SentDoctorAsync()
    {
        var userId = await ReadyDoctorAsync(NewNumber());
        (await Applications.RequestPublishAsync(userId)).ShouldBeEmpty();

        return userId;
    }

    private async Task<long> PublishedDoctorAsync()
    {
        var userId = await SentDoctorAsync();
        var application = await ApplicationAsync(userId);
        await AsReviewerAsync(() => Reviews.AcceptAsync(application.Id, application.RowVersion));

        return userId;
    }

    private async Task AsReviewerAsync(Func<Task> work)
    {
        using (Resolve<IAbpSession>().Use(null, ReviewerId))
        {
            await work();
        }
    }

    private static async Task<string> ErrorAsync(Func<Task> work)
    {
        try
        {
            await work();
            return null;
        }
        catch (UserFriendlyException exception)
        {
            return exception.Message;
        }
    }

    private Task RunExpiryAsync() => Resolve<DocumentExpiryManager>().RunAsync();

    private async Task<DoctorApplication> ApplicationAsync(long userId)
    {
        return (await Applications.GetAsync(userId)).Application;
    }

    private async Task<DoctorProfileChange> ChangeAsync(long userId)
    {
        var doctorId = (await DoctorAsync(userId)).Id;

        return await InUnitOfWorkAsync(() => Changes.FindLastAsync(doctorId));
    }

    private async Task<List<OutboxMessage>> OutboxAsync(long userId)
    {
        var doctorId = (await DoctorAsync(userId)).Id;
        var messages = await InUnitOfWorkAsync(async () => await (await ContextAsync()).OutboxMessages.AsNoTracking()
            .Where(m => m.EventType == DoctorNotification.Type).OrderBy(m => m.Id).ToListAsync());

        return messages
            .Where(m => JsonSerializer.Deserialize<DoctorNotification.Payload>(m.PayloadJson).DoctorId == doctorId)
            .ToList();
    }

    private async Task<List<DoctorMessage>> MessagesAsync(long userId)
    {
        return (await OutboxAsync(userId))
            .ConvertAll(m => JsonSerializer.Deserialize<DoctorNotification.Payload>(m.PayloadJson).Message);
    }
}

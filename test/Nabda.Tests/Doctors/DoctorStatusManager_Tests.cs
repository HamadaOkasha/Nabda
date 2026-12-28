using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.Localization;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Doctors;
using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Doctors;

public class DoctorStatusManager_Tests : NabdaTestBase
{
    private readonly DoctorStatusManager _manager;

    public DoctorStatusManager_Tests()
    {
        _manager = Resolve<DoctorStatusManager>();
        LoginAsHostAdmin();
    }

    [Fact]
    public async Task Application_Should_Allow_These_Transitions_Only()
    {
        using var _ = CultureInfoHelper.Use("en");
        var legal = new[]
        {
            (ApplicationStatus.Draft, ApplicationStatus.LicenseReview),
            (ApplicationStatus.LicenseReview, ApplicationStatus.Published),
            (ApplicationStatus.LicenseReview, ApplicationStatus.LicenseRejected),
            (ApplicationStatus.LicenseRejected, ApplicationStatus.LicenseReview),
            (ApplicationStatus.Published, ApplicationStatus.PaymentUnderReview),
            (ApplicationStatus.PaymentUnderReview, ApplicationStatus.Published),
            (ApplicationStatus.PaymentUnderReview, ApplicationStatus.Provisioning),
            (ApplicationStatus.Published, ApplicationStatus.Provisioning),
            (ApplicationStatus.Provisioning, ApplicationStatus.Completed)
        };
        var all = Enum.GetValues<ApplicationStatus>();
        var id = 0;

        foreach (var from in all)
        {
            foreach (var to in all)
            {
                var application = new DoctorApplication { Id = ++id };
                Set(application, nameof(application.Status), from);

                if (legal.Contains((from, to)))
                {
                    await ChangeAsync(application, to, " The photo is not clear ");

                    application.Status.ShouldBe(to, $"{from} to {to}");
                    var entry = await UsingDbContextAsync(c =>
                        c.DoctorApplicationStatusHistory.SingleAsync(h => h.ApplicationId == application.Id));
                    entry.FromStatus.ShouldBe(from);
                    entry.ToStatus.ShouldBe(to);
                    entry.Reason.ShouldBe("The photo is not clear");
                    entry.CreatorUserId.ShouldBe(AbpSession.UserId);
                    entry.CreationTime.ShouldNotBe(default);
                    application.RejectReason.ShouldBe(
                        to == ApplicationStatus.LicenseRejected ? "The photo is not clear" : null);
                }
                else
                {
                    var error = await Should.ThrowAsync<UserFriendlyException>(
                        () => ChangeAsync(application, to, "Reason"), $"{from} to {to}");

                    error.Message.ShouldBe("This step is not allowed in the current state of the application.");
                    application.Status.ShouldBe(from);
                }
            }
        }

        (await UsingDbContextAsync(c => c.DoctorApplicationStatusHistory.CountAsync())).ShouldBe(legal.Length);
    }

    [Fact]
    public void Document_Should_Allow_The_Legal_Transitions_Only()
    {
        using var _ = CultureInfoHelper.Use("en");
        var legal = new[]
        {
            (DocumentStatus.Pending, DocumentStatus.Accepted),
            (DocumentStatus.Pending, DocumentStatus.Rejected),
            (DocumentStatus.Pending, DocumentStatus.Superseded),
            (DocumentStatus.Accepted, DocumentStatus.Superseded)
        };
        var all = Enum.GetValues<DocumentStatus>();

        foreach (var from in all)
        {
            foreach (var to in all)
            {
                var document = new DoctorDocument();
                Set(document, nameof(document.Status), from);

                if (legal.Contains((from, to)))
                {
                    _manager.Change(document, to, "Expired");

                    document.Status.ShouldBe(to, $"{from} to {to}");
                    var reviewed = to != DocumentStatus.Superseded;
                    document.ReviewedBy.ShouldBe(reviewed ? AbpSession.UserId : null);
                    document.ReviewedAt.HasValue.ShouldBe(reviewed);
                    document.RejectReason.ShouldBe(to == DocumentStatus.Rejected ? "Expired" : null);
                }
                else
                {
                    Should.Throw<UserFriendlyException>(
                            () => _manager.Change(document, to, "Reason"), $"{from} to {to}")
                        .Message.ShouldBe("This step is not allowed in the current state of the document.");
                    document.Status.ShouldBe(from);
                    document.ReviewedBy.ShouldBeNull();
                }
            }
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("too long")]
    public async Task Rejection_Should_Need_A_Short_Reason(string reason)
    {
        if (reason == "too long")
        {
            reason = new string('a', Doctor.MaxReasonLength + 1);
        }

        var application = new DoctorApplication { Id = 1 };
        Set(application, nameof(application.Status), ApplicationStatus.LicenseReview);
        var document = new DoctorDocument();

        await Should.ThrowAsync<UserFriendlyException>(
            () => ChangeAsync(application, ApplicationStatus.LicenseRejected, reason));
        Should.Throw<UserFriendlyException>(() => _manager.Change(document, DocumentStatus.Rejected, reason));

        application.Status.ShouldBe(ApplicationStatus.LicenseReview);
        document.Status.ShouldBe(DocumentStatus.Pending);
    }

    // The statuses have no public setter: only the manager changes them.
    private static void Set<T>(T entity, string property, object value)
    {
        typeof(T).GetProperty(property).SetValue(entity, value);
    }

    private async Task ChangeAsync(DoctorApplication application, ApplicationStatus status, string reason)
    {
        using var unitOfWork = Resolve<IUnitOfWorkManager>().Begin();
        await _manager.ChangeAsync(application, status, reason);
        await unitOfWork.CompleteAsync();
    }
}

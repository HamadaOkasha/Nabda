using Abp.Configuration;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.Localization;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Authorization.Users;
using Nabda.Branches;
using Nabda.Doctors;
using Nabda.Editions;
using Nabda.Features;
using Nabda.Geography;
using Nabda.MultiTenancy;
using Nabda.Subscriptions;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

public class ClinicActivation_Tests : PaidClinicSqlTestBase
{
    public ClinicActivation_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
    }

    [Fact]
    public async Task Activating_Should_Move_The_Doctor_With_Everything_To_A_New_Clinic()
    {
        var userId = await PublishedDoctorAsync();
        var before = await UserAsync(userId);
        await InUnitOfWorkAsync(() => Resolve<IRepository<Setting, long>>().InsertAsync(
            new Setting(null, userId, LocalizationSettingNames.DefaultLanguage, "en")));
        var branches = await AddBranchesAsync(userId, true, true);
        await DeleteBranchAsync(userId, branches[1]);
        var bystander = await PublishedDoctorAsync();
        await AddBranchesAsync(bystander, true);
        var bystanderId = (await DoctorAsync(bystander)).Id;

        await ActivateAsync(userId, await PlanAsync());

        var doctor = await DoctorAsync(userId);
        var tenantId = doctor.TenantId.ShouldNotBeNull();
        var user = await UserAsync(userId);
        user.TenantId.ShouldBe(tenantId);
        user.UserType.ShouldBe(UserType.Doctor);
        user.Password.ShouldBe(before.Password);
        user.SecurityStamp.ShouldNotBe(before.SecurityStamp);

        await InClinicAsync(tenantId, async () =>
        {
            (await Resolve<UserManager>().IsGrantedAsync(userId, PermissionNames.Clinic_Branches)).ShouldBeTrue();
            (await Resolve<ISettingManager>().GetSettingValueForUserAsync(
                LocalizationSettingNames.DefaultLanguage, tenantId, userId)).ShouldBe("en");
            var context = await ContextAsync();
            // The deleted one has moved too
            (await context.Branches.IgnoreQueryFilters().Where(b => b.OwnerDoctorId == doctor.Id).ToListAsync())
                .ShouldAllBe(b => b.TenantId == tenantId);
            (await context.Branches.SingleAsync()).Id.ShouldBe(branches[0]);
            (await context.Branches.IgnoreQueryFilters().SingleAsync(b => b.OwnerDoctorId == bystanderId))
                .TenantId.ShouldBeNull();
            (await context.DoctorSettings.CountAsync()).ShouldBe(1);
            var subscription = await context.Subscriptions.SingleAsync(s => s.TenantId == tenantId);
            subscription.State.ShouldBe(SubscriptionState.PendingApproval);
            subscription.PeriodEnd.ShouldBeNull();
            var payment = await context.PlatformPayments.SingleAsync(p => p.DoctorId == doctor.Id);
            payment.ExpectedAmount.ShouldBe(Price);
            payment.CreatorUserId.ShouldBe(ReviewerId);
        });

        (await StatusAsync(userId)).ShouldBe(ApplicationStatus.Completed);
        (await MessagesAsync(userId)).Last().ShouldBe(DoctorMessage.ClinicReady);
        (await AllowsBookingAsync(tenantId)).ShouldBeFalse();
    }

    [Fact]
    public async Task Parallel_Activations_Should_Create_One_Clinic_And_Record_One_Payment()
    {
        var userId = await PublishedDoctorAsync();
        var planId = await PlanAsync();
        var application = await ApplicationAsync(userId);

        var errors = await ParallelAsync(5, _ => ErrorAsync(() => AsReviewerAsync(
            () => Activation.ActivateAsync(application.Id, application.RowVersion, planId, Cash()))));

        errors.Count(e => e == null).ShouldBe(1);
        errors.Where(e => e != null).ShouldAllBe(e => e == Text("ReviewHasChanged"));
        await InUnitOfWorkAsync(async () =>
        {
            var context = await ContextAsync();
            (await context.Tenants.CountAsync(t => t.DoctorApplicationId == application.Id)).ShouldBe(1);
            (await context.PlatformPayments.CountAsync(p => p.DoctorId == application.DoctorId)).ShouldBe(1);
        });
    }

    [Fact]
    public async Task One_Transfer_Should_Not_Pay_For_Two_Doctors()
    {
        var planId = await PlanAsync();
        var doctors = new[] { await PublishedDoctorAsync(), await PublishedDoctorAsync() };
        var reference = "ref-" + Guid.NewGuid().ToString("N");

        var errors = await ParallelAsync(2, i => ErrorAsync(() => ActivateAsync(
            doctors[i], planId, Cash() with
            {
                // The same transfer, recorded by two people in their own way
                Method = i == 0 ? PlatformPaymentMethod.InstaPay : PlatformPaymentMethod.BankTransfer,
                ReferenceNumber = i == 0 ? reference : " " + reference.ToUpperInvariant().Insert(6, " ")
            })));

        errors.Single(e => e != null).ShouldBe(Text("PaymentReferenceUsed"));
        var refused = doctors[errors[0] == null ? 1 : 0];
        (await DoctorAsync(refused)).TenantId.ShouldBeNull();
        (await StatusAsync(refused)).ShouldBe(ApplicationStatus.Published);
    }

    [Fact]
    public async Task A_Failure_Half_Way_Should_Leave_Nothing_Behind()
    {
        var userId = await PublishedDoctorAsync();
        var doctorId = (await DoctorAsync(userId)).Id;
        var planId = await PlanAsync();
        // The name that the new clinic would get
        var inTheWay = await InUnitOfWorkAsync(() =>
            Resolve<IRepository<Tenant>>().InsertAndGetIdAsync(new Tenant("d" + doctorId, "x")));

        await Should.ThrowAsync<Exception>(() => ActivateAsync(userId, planId));

        (await StatusAsync(userId)).ShouldBe(ApplicationStatus.Published);
        (await UserAsync(userId)).UserType.ShouldBe(UserType.Applicant);
        (await InUnitOfWorkAsync(async () =>
            await (await ContextAsync()).PlatformPayments.CountAsync(p => p.DoctorId == doctorId))).ShouldBe(0);

        await InUnitOfWorkAsync(async () =>
            (await Resolve<IRepository<Tenant>>().GetAsync(inTheWay)).TenancyName = "x" + Guid.NewGuid().ToString("N"));
        await ActivateAsync(userId, planId);
    }

    [Fact]
    public async Task A_Failure_After_The_Rows_Have_Moved_Should_Move_Them_Back()
    {
        var userId = await PublishedDoctorAsync();
        var doctorId = (await DoctorAsync(userId)).Id;
        await AddBranchesAsync(userId, true);
        var planId = await PlanAsync(maxBranches: 4);
        // The limit is read after the move
        await InUnitOfWorkAsync(async () => (await (await ContextAsync()).EditionFeatureSettings
            .SingleAsync(f => f.EditionId == planId && f.Name == NabdaFeatures.MaxBranches)).Value = "broken");

        await Should.ThrowAsync<FormatException>(() => ActivateAsync(userId, planId));

        (await UserAsync(userId)).TenantId.ShouldBeNull();
        (await InUnitOfWorkAsync(async () => await (await ContextAsync()).Branches.IgnoreQueryFilters()
            .SingleAsync(b => b.OwnerDoctorId == doctorId))).TenantId.ShouldBeNull();
        await InUnitOfWorkAsync(async () =>
            (await (await ContextAsync()).Subscriptions.CountAsync(s => s.PlanId == planId)).ShouldBe(0));
    }

    [Fact]
    public async Task A_Suspended_Doctor_Should_Change_Nothing()
    {
        var userId = await PublishedDoctorAsync();
        await Activation.SuspendAsync((await DoctorAsync(userId)).Id, "Complaint");

        await ShouldBeRefusedAsync(() => UploadAsync(userId, DocumentType.SyndicateCard, "C-9"), "DoctorAccountNotActive");
        await ShouldBeRefusedAsync(() => Resolve<DoctorProfileChangeManager>().RequestAsync(
            userId, new ProfileChangeRequest("Other Name", null, null, null)), "DoctorAccountNotActive");
    }

    [Fact]
    public async Task Bad_Payments_Should_Be_Refused()
    {
        var userId = await PublishedDoctorAsync();
        var planId = await PlanAsync();
        var onHold = await PlanAsync(isActive: false);
        Task Refused(PaymentDetails payment, string text) =>
            ShouldBeRefusedAsync(() => ActivateAsync(userId, planId, payment), text);

        await ShouldBeRefusedAsync(() => ActivateAsync(userId, onHold), "PlanNotAvailable");
        await Refused(Cash() with { Amount = 0 }, "PaymentAmountInvalid");
        await Refused(Cash() with { Amount = 1.001m }, "PaymentAmountInvalid");
        await Refused(Cash() with { Method = PlatformPaymentMethod.Free }, "PaymentAmountInvalid");
        await Refused(Cash() with { Amount = Price - 1 }, "PaymentNoteRequired");
        await Refused(Cash() with { Months = 2 }, "PaymentNoteRequired");
        await Refused(Cash() with { PaidOn = Today.AddDays(1) }, "PaymentDateInvalid");
        await Refused(Cash() with { PaidOn = default }, "PaymentDateInvalid");
        await Refused(Cash() with { Method = PlatformPaymentMethod.Wallet, ReferenceNumber = " " }, "PaymentReferenceRequired");

        await ActivateAsync(userId, planId, Cash() with { Method = PlatformPaymentMethod.Free, Amount = 0, Note = "Trial" });
    }

    [Fact]
    public async Task Branches_Over_The_Limit_Should_Be_Paused_With_The_Oldest_Published_Kept()
    {
        var userId = await PublishedDoctorAsync();
        var branches = await AddBranchesAsync(userId, false, true, true, true);

        await ActivateAsync(userId, await PlanAsync(maxBranches: 2));

        await InClinicAsync((await DoctorAsync(userId)).TenantId.Value, async () =>
        {
            var all = await (await ContextAsync()).Branches.ToListAsync();
            all.Where(b => b.IsActive).Select(b => b.Id).ShouldBe(new[] { branches[1], branches[2] }, ignoreOrder: true);
            all.Where(b => !b.IsActive).ShouldAllBe(b => b.InactiveReason == BranchInactiveReason.PlanLimit);
        });
    }

    [Fact]
    public async Task The_Time_Should_Start_With_The_Final_Approval()
    {
        var userId = await PublishedDoctorAsync();
        var early = await ApplicationAsync(userId);
        await ShouldBeRefusedAsync(() => AsReviewerAsync(
            () => Activation.ApproveAsync(early.Id, early.RowVersion, null)), "DoctorApplicationStatusChangeNotAllowed");
        await ActivateAsync(userId, await PlanAsync(), Cash() with { Months = 3, Amount = 3 * Price });
        var tenantId = (await DoctorAsync(userId)).TenantId.Value;

        await ChangeLicenseExpiryAsync(userId, Today.AddDays(-1));
        await ShouldBeRefusedAsync(() => ApproveAsync(userId), "DoctorDocumentsNotValid");
        await ChangeLicenseExpiryAsync(userId, Today.AddDays(90));

        var application = await ApplicationAsync(userId);
        var errors = await ParallelAsync(3, _ => ErrorAsync(() => AsReviewerAsync(
            () => Activation.ApproveAsync(application.Id, application.RowVersion, DoctorTitle.Specialist))));

        errors.Count(e => e == null).ShouldBe(1);
        var doctor = await DoctorAsync(userId);
        doctor.VerificationStatus.ShouldBe(VerificationStatus.Approved);
        doctor.ApprovedTitle.ShouldBe(DoctorTitle.Specialist);
        doctor.FinalApprovedAt.ShouldNotBeNull();
        var subscription = await SubscriptionAsync(tenantId);
        subscription.PeriodEnd.ShouldBe(SubscriptionDates.GetEnd(Today, 3, Today.Day));
        (await PeriodsAsync(subscription.Id)).ShouldBe(new[] { (Today, subscription.PeriodEnd.Value) });
        (await AllowsBookingAsync(tenantId)).ShouldBeTrue();
    }

    [Fact]
    public async Task A_Final_Rejection_Should_Close_The_Clinic_And_Give_The_Payment_Back_Once()
    {
        var userId = await PublishedDoctorAsync();
        var early = await ApplicationAsync(userId);
        await ShouldBeRefusedAsync(
            () => Activation.RejectAsync(early.Id, early.RowVersion, "x"), "DoctorApplicationStatusChangeNotAllowed");
        await ActivateAsync(userId, await PlanAsync());
        var doctorId = (await DoctorAsync(userId)).Id;
        var refund = new RefundDetails(PlatformPaymentMethod.InstaPay, "back-" + Guid.NewGuid().ToString("N"), Today, " ");
        await ShouldBeRefusedAsync(() => Activation.RefundAsync(doctorId, refund), "NothingToRefund");

        // Waiting for a review, with a licence number that nobody else can take meanwhile
        var wanted = "W" + NewNumber();
        await InUnitOfWorkAsync(async () =>
        {
            (await ContextAsync()).AddRange(
                new DoctorProfileChange { DoctorId = doctorId, Status = ProfileChangeStatus.Pending, NewLicenseNumber = wanted },
                new DoctorDocument
                {
                    DoctorId = doctorId, Type = DocumentType.PracticeLicense, Number = wanted,
                    ExpiryDate = Today.AddDays(90), FileId = (await (await ContextAsync()).DoctorDocuments
                        .FirstAsync(d => d.DoctorId == doctorId && d.Type == DocumentType.PracticeLicense)).FileId
                });
        });

        var application = await ApplicationAsync(userId);
        await ShouldBeRefusedAsync(
            () => Activation.RejectAsync(application.Id, application.RowVersion, " "), "RejectReasonRequired");
        var errors = await ParallelAsync(3, _ => ErrorAsync(() => AsReviewerAsync(
            () => Activation.RejectAsync(application.Id, application.RowVersion, "Not a doctor"))));
        errors.Count(e => e == null).ShouldBe(1);

        var doctor = await DoctorAsync(userId);
        (doctor.AccountStatus, doctor.VerificationStatus).ShouldBe((AccountStatus.Disabled, VerificationStatus.Rejected));
        doctor.AccountStatusReason.ShouldBe("Not a doctor");
        doctor.LicenseNumber.ShouldBeNull();
        var subscription = await SubscriptionAsync(doctor.TenantId.Value);
        subscription.State.ShouldBe(SubscriptionState.Cancelled);
        (await AllowsBookingAsync(doctor.TenantId.Value)).ShouldBeFalse();
        (await MessagesAsync(userId)).Last().ShouldBe(DoctorMessage.FinallyRejected);

        await InUnitOfWorkAsync(async () =>
        {
            var context = await ContextAsync();
            (await context.DoctorProfileChanges.SingleAsync(c => c.DoctorId == doctorId)).Status.ShouldBe(ProfileChangeStatus.Rejected);
            (await context.DoctorDocuments.CountAsync(d => d.DoctorId == doctorId && d.Status == DocumentStatus.Pending)).ShouldBe(0);
        });

        // For good
        await ShouldBeRefusedAsync(() => ApproveAsync(userId), "DoctorAccountNotActive");
        await ShouldBeRefusedAsync(() => Activation.ReactivateAsync(doctorId), "DoctorAccountStatusChangeNotAllowed");
        await ShouldBeRefusedAsync(() => RenewAsync(subscription), "SubscriptionNotStarted");

        await ShouldBeRefusedAsync(
            () => Activation.RefundAsync(doctorId, refund with { Method = PlatformPaymentMethod.Free }), "PaymentMethodNotAllowed");
        await ShouldBeRefusedAsync(
            () => Activation.RefundAsync(doctorId, refund with { ReferenceNumber = null }), "PaymentReferenceRequired");
        await ShouldBeRefusedAsync(
            () => Activation.RefundAsync(doctorId, refund with { RefundedOn = Today.AddDays(1) }), "RefundDateInvalid");
        errors = await ParallelAsync(3, _ => ErrorAsync(() => AsReviewerAsync(() => Activation.RefundAsync(doctorId, refund))));
        errors.Count(e => e == null).ShouldBe(1);
        errors.Where(e => e != null).ShouldAllBe(e => e == Text("NothingToRefund"));
        await InUnitOfWorkAsync(async () =>
        {
            var saved = await (
                from r in (await ContextAsync()).PlatformRefunds
                join p in (await ContextAsync()).PlatformPayments on r.PlatformPaymentId equals p.Id
                where p.DoctorId == doctorId
                select r).SingleAsync();
            (saved.Amount, saved.Note, saved.CreatorUserId).ShouldBe((Price, null, ReviewerId));
        });
        (await MessagesAsync(userId)).Last().ShouldBe(DoctorMessage.PaymentReturned);
    }

    [Fact]
    public async Task Free_Time_Should_Have_Nothing_To_Give_Back_And_An_Approved_Doctor_Cannot_Be_Rejected()
    {
        var free = await PublishedDoctorAsync();
        await ActivateAsync(
            free, await PlanAsync(), Cash() with { Method = PlatformPaymentMethod.Free, Amount = 0, Note = "Trial" });
        var application = await ApplicationAsync(free);
        await Activation.RejectAsync(application.Id, application.RowVersion, "x");
        var doctorId = (await DoctorAsync(free)).Id;
        await ShouldBeRefusedAsync(() => Activation.RefundAsync(
            doctorId, new RefundDetails(PlatformPaymentMethod.Cash, null, Today, null)), "NothingToRefund");

        var approved = await PublishedDoctorAsync();
        await ActivateAsync(approved, await PlanAsync());
        await ApproveAsync(approved);
        application = await ApplicationAsync(approved);
        await ShouldBeRefusedAsync(() => Activation.RejectAsync(
            application.Id, application.RowVersion, "x"), "DoctorApplicationStatusChangeNotAllowed");
    }

    [Fact]
    public async Task A_Renewal_Should_Add_Time_Once_And_Start_Again_After_Expiry()
    {
        var userId = await PublishedDoctorAsync();
        await ActivateAsync(userId, await PlanAsync());
        var tenantId = (await DoctorAsync(userId)).TenantId.Value;
        var pending = await SubscriptionAsync(tenantId);
        await ShouldBeRefusedAsync(() => RenewAsync(pending), "SubscriptionNotStarted");
        await ApproveAsync(userId);
        var first = await SubscriptionAsync(tenantId);

        var errors = await ParallelAsync(3, _ => ErrorAsync(() => RenewAsync(first)));

        errors.Count(e => e == null).ShouldBe(1);
        errors.Where(e => e != null).ShouldAllBe(e => e == Text("ReviewHasChanged"));
        var renewed = await SubscriptionAsync(tenantId);
        renewed.PeriodEnd.ShouldBe(SubscriptionDates.GetEnd(first.PeriodEnd.Value.AddDays(1), 1, Today.Day));
        (await PeriodsAsync(first.Id)).Last().ShouldBe((first.PeriodEnd.Value.AddDays(1), renewed.PeriodEnd.Value));

        // The last day still counts, the day after does not
        await SetPeriodEndAsync(renewed.Id, Today);
        (await AllowsBookingAsync(tenantId)).ShouldBeTrue();
        await SetPeriodEndAsync(renewed.Id, Today.AddDays(-1));
        (await AllowsBookingAsync(tenantId)).ShouldBeFalse();

        await RenewAsync(await SubscriptionAsync(tenantId));
        var again = await SubscriptionAsync(tenantId);
        again.PeriodStart.ShouldBe(Today);
        again.PeriodEnd.ShouldBe(SubscriptionDates.GetEnd(Today, 1, Today.Day));
        (await AllowsBookingAsync(tenantId)).ShouldBeTrue();
    }

    [Fact]
    public async Task Suspending_Should_Need_A_Reason_And_Stop_Activation()
    {
        var userId = await PublishedDoctorAsync();
        var doctorId = (await DoctorAsync(userId)).Id;
        var planId = await PlanAsync();

        await ShouldBeRefusedAsync(() => Activation.SuspendAsync(doctorId, " "), "RejectReasonRequired");
        await Activation.SuspendAsync(doctorId, "Complaint");
        await ShouldBeRefusedAsync(() => Activation.SuspendAsync(doctorId, "Again"), "DoctorAccountStatusChangeNotAllowed");
        (await DoctorAsync(userId)).AccountStatusReason.ShouldBe("Complaint");
        await ShouldBeRefusedAsync(() => ActivateAsync(userId, planId), "DoctorAccountNotActive");

        await Activation.ReactivateAsync(doctorId);
        (await DoctorAsync(userId)).AccountStatusReason.ShouldBeNull();
        await ActivateAsync(userId, planId);
    }

    [Theory]
    [InlineData(8, null)]
    [InlineData(7, SubscriptionThreshold.SevenDays)]
    [InlineData(3, SubscriptionThreshold.SevenDays)]
    [InlineData(2, SubscriptionThreshold.TwoDays)]
    [InlineData(0, SubscriptionThreshold.TwoDays)]
    [InlineData(-1, SubscriptionThreshold.Ended)]
    [InlineData(-7, SubscriptionThreshold.Ended)]
    [InlineData(-8, null)]
    public void Reminders_Should_Start_A_Week_Before_The_End(int daysLeft, SubscriptionThreshold? expected)
    {
        SubscriptionReminderManager.GetThreshold(Today.AddDays(daysLeft), Today).ShouldBe(expected);
    }

    [Fact]
    public async Task Reminders_Should_Be_Sent_Once_For_Each_Step_And_Start_Again_After_A_Renewal()
    {
        var userId = await PublishedDoctorAsync();
        await ActivateAsync(userId, await PlanAsync());
        await ApproveAsync(userId);
        var doctor = await DoctorAsync(userId);
        var subscription = await SubscriptionAsync(doctor.TenantId.Value);
        async Task<List<DoctorMessage>> RemindersAsync(int daysLeft)
        {
            await SetPeriodEndAsync(subscription.Id, Today.AddDays(daysLeft));
            // Two servers at once, and once more later
            await ParallelAsync(2, _ => ErrorAsync(() => Resolve<SubscriptionReminderManager>().RunAsync()));
            await Resolve<SubscriptionReminderManager>().RunAsync();
            return (await MessagesAsync(userId)).Where(m => m >= DoctorMessage.SubscriptionEnding).ToList();
        }

        (await RemindersAsync(20)).ShouldBeEmpty();
        (await RemindersAsync(5)).ShouldBe(new[] { DoctorMessage.SubscriptionEnding });
        (await RemindersAsync(5)).Count.ShouldBe(1);
        (await RemindersAsync(-1)).ShouldBe(new[] { DoctorMessage.SubscriptionEnding, DoctorMessage.SubscriptionEnded });

        // Another end date is another time that ends
        (await RemindersAsync(6)).Count.ShouldBe(3);

        await Activation.SuspendAsync(doctor.Id, "Complaint");
        (await RemindersAsync(1)).Count.ShouldBe(3);
    }

    [Fact]
    public async Task Hiding_Should_Need_A_Reason_And_Be_Undone()
    {
        var userId = await PublishedDoctorAsync();
        var doctorId = (await DoctorAsync(userId)).Id;

        await ShouldBeRefusedAsync(() => Activation.HideAsync(doctorId, " "), "RejectReasonRequired");
        await ShouldBeRefusedAsync(() => Activation.ShowAsync(doctorId), "DoctorAccountStatusChangeNotAllowed");
        await Activation.HideAsync(doctorId, "Wrong photo");
        await ShouldBeRefusedAsync(() => Activation.HideAsync(doctorId, "Again"), "DoctorAccountStatusChangeNotAllowed");
        var hidden = await DoctorAsync(userId);
        hidden.HiddenAt.ShouldNotBeNull();
        hidden.HiddenReason.ShouldBe("Wrong photo");
        hidden.AccountStatus.ShouldBe(AccountStatus.Active);

        await Activation.ShowAsync(doctorId);
        var shown = await DoctorAsync(userId);
        shown.HiddenAt.ShouldBeNull();
        shown.HiddenReason.ShouldBeNull();
    }

    [Fact]
    public async Task Payments_Should_Not_Be_Changed_Or_Deleted()
    {
        var userId = await PublishedDoctorAsync();
        await ActivateAsync(userId, await PlanAsync());
        var doctorId = (await DoctorAsync(userId)).Id;

        await Should.ThrowAsync<InvalidOperationException>(() => InUnitOfWorkAsync(async () =>
            (await Resolve<IRepository<PlatformPayment, long>>().SingleAsync(p => p.DoctorId == doctorId)).Amount = 1));
        await Should.ThrowAsync<InvalidOperationException>(() => InUnitOfWorkAsync(() =>
            Resolve<IRepository<PlatformPayment, long>>().DeleteAsync(p => p.DoctorId == doctorId)));
    }
}

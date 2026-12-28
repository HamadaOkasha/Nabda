using Abp.Configuration;
using Abp.Domain.Repositories;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Users;
using Nabda.Branches;
using Nabda.Configuration;
using Nabda.Doctors;
using Nabda.Staff;
using Nabda.Subscriptions;
using Shouldly;
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

public class PaymentRequest_Tests : PaidClinicSqlTestBase
{
    public PaymentRequest_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
    }

    private PaymentRequestManager Requests => Resolve<PaymentRequestManager>();

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await SetInstructionsAsync("Pay here");
    }

    [Fact]
    public async Task Nothing_Should_Be_Sent_Before_There_Are_Instructions()
    {
        var userId = await PublishedDoctorAsync();
        var planId = await PlanAsync();
        await SetInstructionsAsync("");

        await ShouldBeRefusedAsync(() => SendAsync(userId, planId, Transfer()), "PayContactUs");
    }

    [Fact]
    public async Task A_Receipt_Should_Wait_Alone_And_Open_Nothing()
    {
        var userId = await PublishedDoctorAsync();
        var planId = await PlanAsync();
        var application = await ApplicationAsync(userId);

        var errors = await ParallelAsync(4, _ => ErrorAsync(() => SendAsync(userId, planId, Transfer())));

        errors.Count(e => e == null).ShouldBe(1);
        errors.Where(e => e != null).ShouldAllBe(e => e == Text("PaymentRequestWaiting"));
        (await StatusAsync(userId)).ShouldBe(ApplicationStatus.PaymentUnderReview);
        (await DoctorAsync(userId)).TenantId.ShouldBeNull();

        // Not by hand meanwhile, with the version from before the receipt or after it
        await ShouldBeRefusedAsync(() => AsReviewerAsync(
            () => Activation.ActivateAsync(application.Id, application.RowVersion, planId, Cash())), "ReviewHasChanged");
        await ShouldBeRefusedAsync(() => ActivateAsync(userId, planId), "PaymentRequestToReview");
    }

    [Fact]
    public async Task Receipts_That_Cannot_Be_Right_Should_Be_Refused()
    {
        var planId = await PlanAsync();
        var used = Transfer();
        await ActivateAsync(await PublishedDoctorAsync(), planId, used);
        var userId = await PublishedDoctorAsync();
        Task Refused(PaymentDetails payment, string text) =>
            ShouldBeRefusedAsync(() => SendAsync(userId, planId, payment), text);

        await Refused(Transfer() with { Method = PlatformPaymentMethod.Cash }, "PaymentMethodNotAllowed");
        await Refused(Transfer() with { Method = PlatformPaymentMethod.Free, Amount = 0 }, "PaymentMethodNotAllowed");
        await Refused(Transfer() with { ReferenceNumber = " " }, "PaymentReferenceRequired");
        await Refused(Transfer() with { PaidOn = Today.AddDays(1) }, "PaymentDateInvalid");
        await Refused(used, "PaymentReferenceUsed");
        var onHold = await PlanAsync(isActive: false);
        await ShouldBeRefusedAsync(() => SendAsync(userId, onHold, Transfer()), "PlanNotAvailable");
        (await StatusAsync(userId)).ShouldBe(ApplicationStatus.Published);

        // Before the licence was accepted there is nothing to pay for
        var early = await CreateDoctorAsync();
        await ShouldBeRefusedAsync(
            () => SendAsync(early, planId, Transfer()), "DoctorApplicationStatusChangeNotAllowed");
    }

    [Fact]
    public async Task A_Rejected_Doctor_Should_Read_Why_And_Send_Again()
    {
        var userId = await PublishedDoctorAsync();
        var planId = await PlanAsync();
        var request = await SendAsync(userId, planId, Transfer());

        await ShouldBeRefusedAsync(() => RejectAsync(request, " "), "RejectReasonRequired");
        // They have no reference, so the same transfer could be used again
        await ShouldBeRefusedAsync(() => ConfirmAsync(request, Cash()), "PaymentMethodNotAllowed");
        await RejectAsync(request, "Nothing arrived");

        (await StatusAsync(userId)).ShouldBe(ApplicationStatus.Published);
        (await MessagesAsync(userId)).Last().ShouldBe(DoctorMessage.PaymentRejected);
        var rejected = await RequestAsync(request.Id);
        rejected.RejectReason.ShouldBe("Nothing arrived");
        rejected.ReviewedByUserId.ShouldBe(ReviewerId);
        await ShouldBeRefusedAsync(() => ConfirmAsync(request, Transfer()), "ReviewHasChanged");
        await ShouldBeRefusedAsync(() => ConfirmAsync(rejected, Transfer()), "ReviewHasChanged");

        await SendAsync(userId, planId, Transfer());
    }

    [Fact]
    public async Task Parallel_Decisions_Should_Leave_One()
    {
        var userId = await PublishedDoctorAsync();
        var request = await SendAsync(userId, await PlanAsync(), Transfer());

        var errors = await ParallelAsync(4, i => ErrorAsync(() =>
            i == 0 ? RejectAsync(request, "Nothing arrived") : ConfirmAsync(request, Transfer())));

        errors.Count(e => e == null).ShouldBe(1);
        errors.Where(e => e != null).ShouldAllBe(e => e == Text("ReviewHasChanged"));
        var doctor = await DoctorAsync(userId);
        var payments = await PaymentsAsync(doctor.Id);
        var isConfirmed = (await RequestAsync(request.Id)).Status == PaymentRequestStatus.Confirmed;
        payments.Length.ShouldBe(isConfirmed ? 1 : 0);
        (doctor.TenantId != null).ShouldBe(isConfirmed);
    }

    [Fact]
    public async Task Confirming_Should_Open_The_Clinic_With_What_Was_Received()
    {
        var userId = await PublishedDoctorAsync();
        var planId = await PlanAsync();
        var request = await SendAsync(userId, planId, Transfer() with { Months = 3, Amount = 3 * Price });
        // Taken off sale after the doctor has paid
        await InUnitOfWorkAsync(async () =>
            (await Resolve<IRepository<SubscriptionPlan>>().GetAsync(planId)).IsActive = false);
        var received = Transfer() with { Months = 2, Amount = 2 * Price };

        await ConfirmAsync(request, received);

        var doctor = await DoctorAsync(userId);
        doctor.TenantId.ShouldNotBeNull();
        (await StatusAsync(userId)).ShouldBe(ApplicationStatus.Completed);
        var payment = (await PaymentsAsync(doctor.Id)).ShouldHaveSingleItem();
        payment.Months.ShouldBe(2);
        payment.Amount.ShouldBe(2 * Price);
        var confirmed = await RequestAsync(request.Id);
        confirmed.PaymentId.ShouldBe(payment.Id);
        confirmed.Amount.ShouldBe(3 * Price);

        // The time has not started
        await ShouldBeRefusedAsync(() => SendAsync(userId, planId, Transfer()), "SubscriptionNotStarted");
    }

    [Fact]
    public async Task A_Reference_Used_Meanwhile_Should_Stop_The_Confirmation()
    {
        var planId = await PlanAsync();
        var transfer = Transfer();
        var first = await SendAsync(await PublishedDoctorAsync(), planId, transfer);
        var userId = await PublishedDoctorAsync();
        var second = await SendAsync(userId, planId, transfer);
        await ConfirmAsync(first, transfer);

        await ShouldBeRefusedAsync(() => ConfirmAsync(second, transfer), "PaymentReferenceUsed");

        (await DoctorAsync(userId)).TenantId.ShouldBeNull();
        (await RequestAsync(second.Id)).Status.ShouldBe(PaymentRequestStatus.Pending);
    }

    [Fact]
    public async Task A_Plan_That_Costs_The_Same_But_Allows_Less_Should_Wait_Too()
    {
        var userId = await PublishedDoctorAsync();
        await ActivateAsync(userId, await PlanAsync(maxBranches: 3));
        await ApproveAsync(userId);
        var smaller = await PlanAsync(maxBranches: 1, price: Price + 1);

        (await ErrorAsync(() => SendAsync(userId, smaller, Transfer() with { Amount = Price + 1 })))
            .ShouldBe(string.Format(Text("PlanChangeTooEarly"), ClinicActivationManager.DaysToLowerPlan));
    }

    [Theory]
    [InlineData(-3, 0)]
    [InlineData(7, 0)]
    [InlineData(8, 1)]
    [InlineData(31, 1)]
    [InlineData(32, 2)]
    [InlineData(364, 12)]
    public void A_Better_Plan_Should_Be_Paid_For_The_Months_Left(int daysLeft, int months)
    {
        var subscription = new Subscription { PeriodEnd = Today.AddDays(daysLeft) };

        ClinicActivationManager.GetMonthsToTopUp(subscription, Today).ShouldBe(months);
    }

    [Fact]
    public async Task A_Renewal_Should_Move_To_A_Lower_Plan_Late_And_To_A_Higher_One_At_Once()
    {
        var small = await PlanAsync(maxBranches: 1, price: 100, maxReceptionists: 1);
        var large = await PlanAsync(maxBranches: 3, price: 500, maxReceptionists: 3);
        var userId = await PublishedDoctorAsync();
        var branches = await AddBranchesAsync(userId, true, true);
        await ActivateAsync(userId, large, Cash() with { Amount = 500 });
        await ApproveAsync(userId);
        var tenantId = (await DoctorAsync(userId)).TenantId.Value;
        await AddReceptionistsAsync(tenantId, 2);
        var before = await SubscriptionAsync(tenantId);
        var lower = Transfer() with { Amount = 100 };

        (await ErrorAsync(() => SendAsync(userId, small, lower)))
            .ShouldBe(string.Format(Text("PlanChangeTooEarly"), ClinicActivationManager.DaysToLowerPlan));
        await SetPeriodEndAsync(before.Id, Today.AddDays(ClinicActivationManager.DaysToLowerPlan));
        await ConfirmAsync(await SendAsync(userId, small, lower), lower);

        var subscription = await SubscriptionAsync(tenantId);
        subscription.PlanId.ShouldBe(small);
        subscription.PeriodEnd.Value.ShouldBeGreaterThan(Today.AddDays(30));
        await CheckClinicAsync(tenantId, small, new[] { branches[0] }, 1);
        (await MessagesAsync(userId)).Last().ShouldBe(DoctorMessage.SubscriptionRenewed);

        // One month and a few days are left, which count as two
        await SetPeriodEndAsync(subscription.Id, Today.AddDays(35));
        var higher = Transfer() with { Amount = 500 + 2 * 400 };
        await ShouldBeRefusedAsync(async () => await ConfirmAsync(
            await SendAsync(userId, large, higher), higher with { Amount = 500 }), "PaymentNoteRequired");
        await RejectAsync(await PendingAsync(userId), "Less than the price");
        await ConfirmAsync(await SendAsync(userId, large, higher), higher);

        // The branches come back. The doctor opens the accounts of the staff again
        await CheckClinicAsync(tenantId, large, branches.ToArray(), 1);
    }

    private static PaymentDetails Transfer() =>
        new(1, PlatformPaymentMethod.InstaPay, "IP" + RandomNumberGenerator.GetHexString(16), Price, Today, null);

    private Task<PaymentRequest> SendAsync(long userId, int planId, PaymentDetails payment)
    {
        return Requests.SendAsync(userId, planId, payment, new MemoryStream(Pdf));
    }

    private Task ConfirmAsync(PaymentRequest seen, PaymentDetails payment)
    {
        return AsReviewerAsync(() => Requests.ConfirmAsync(seen.Id, seen.RowVersion, payment));
    }

    private Task RejectAsync(PaymentRequest seen, string reason)
    {
        return AsReviewerAsync(() => Requests.RejectAsync(seen.Id, seen.RowVersion, reason));
    }

    private Task<PaymentRequest> RequestAsync(long id)
    {
        return InUnitOfWorkAsync(async () =>
            await (await ContextAsync()).PaymentRequests.AsNoTracking().SingleAsync(r => r.Id == id));
    }

    private async Task<PaymentRequest> PendingAsync(long userId)
    {
        var doctorId = (await DoctorAsync(userId)).Id;
        return await InUnitOfWorkAsync(async () => await (await ContextAsync()).PaymentRequests.AsNoTracking()
            .SingleAsync(r => r.DoctorId == doctorId && r.Status == PaymentRequestStatus.Pending));
    }

    private Task SetInstructionsAsync(string text)
    {
        return InUnitOfWorkAsync(() => Resolve<ISettingManager>().ChangeSettingForApplicationAsync(
            AppSettingNames.PaymentInstructionsAr, text));
    }

    private Task<PlatformPayment[]> PaymentsAsync(int doctorId)
    {
        return InUnitOfWorkAsync(async () => await (await ContextAsync()).PlatformPayments.AsNoTracking()
            .Where(p => p.DoctorId == doctorId).ToArrayAsync());
    }

    private Task AddReceptionistsAsync(int tenantId, int count)
    {
        return InClinicAsync(tenantId, async () =>
        {
            for (var i = 0; i < count; i++)
            {
                var phone = "010" + RandomNumberGenerator.GetInt32(100_000_000).ToString("D8");
                await Resolve<StaffManager>().CreateAsync("Sara " + i, phone, "Test-1234");
            }
        });
    }

    private Task CheckClinicAsync(int tenantId, int planId, int[] branches, int receptionists)
    {
        return InClinicAsync(tenantId, async () =>
        {
            var context = await ContextAsync();
            (await context.Tenants.SingleAsync(t => t.Id == tenantId)).EditionId.ShouldBe(planId);
            var all = await context.Branches.ToListAsync();
            all.Where(b => b.IsActive).Select(b => b.Id).ShouldBe(branches, ignoreOrder: true);
            all.Where(b => !b.IsActive).ShouldAllBe(b => b.InactiveReason == BranchInactiveReason.PlanLimit);
            (await context.Users.CountAsync(u => u.UserType == UserType.Receptionist && u.IsActive))
                .ShouldBe(receptionists);
        });
    }
}

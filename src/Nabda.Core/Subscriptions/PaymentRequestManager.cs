using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.Runtime.Session;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Configuration;
using Nabda.Data;
using Nabda.Doctors;
using Nabda.Files;
using Nabda.Locking;
using Nabda.Notifications;
using Nabda.Outbox;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Transactions;

namespace Nabda.Subscriptions;

/// <summary>
/// The transfers that doctors report: one at a time, for the first payment or a renewal. Sending one opens nothing.
/// </summary>
/// <remarks>Locks: the doctor's application first, then the doctor, as everywhere.</remarks>
public class PaymentRequestManager : DomainService
{
    private readonly DoctorApplicationManager _applicationManager;
    private readonly DoctorDocumentManager _documentManager;
    private readonly DoctorStatusManager _statusManager;
    private readonly PlatformPaymentManager _paymentManager;
    private readonly ClinicActivationManager _activationManager;
    private readonly IRepository<PaymentRequest, long> _requests;
    private readonly IRepository<PlatformPayment, long> _payments;
    private readonly IRepository<Subscription> _subscriptions;
    private readonly IRepository<SubscriptionPlan> _plans;
    private readonly IOutbox _outbox;
    private readonly IAppLock _appLock;
    private readonly IAbpSession _session;

    public PaymentRequestManager(
        DoctorApplicationManager applicationManager,
        DoctorDocumentManager documentManager,
        DoctorStatusManager statusManager,
        PlatformPaymentManager paymentManager,
        ClinicActivationManager activationManager,
        IRepository<PaymentRequest, long> requests,
        IRepository<PlatformPayment, long> payments,
        IRepository<Subscription> subscriptions,
        IRepository<SubscriptionPlan> plans,
        IOutbox outbox,
        IAppLock appLock,
        IAbpSession session)
    {
        _applicationManager = applicationManager;
        _documentManager = documentManager;
        _statusManager = statusManager;
        _paymentManager = paymentManager;
        _activationManager = activationManager;
        _requests = requests;
        _payments = payments;
        _subscriptions = subscriptions;
        _plans = plans;
        _outbox = outbox;
        _appLock = appLock;
        _session = session;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <param name="userId">The doctor's own account. Nobody else has a doctor.</param>
    public Task<PaymentRequest> SendAsync(long userId, int planId, PaymentDetails payment, Stream receipt)
    {
        return _applicationManager.ChangeAsync(userId, async (doctor, application) =>
        {
            if (await _requests.GetAll().AnyAsync(r => r.DoctorId == doctor.Id && r.Status == PaymentRequestStatus.Pending))
            {
                throw new UserFriendlyException(L("PaymentRequestWaiting"));
            }

            var plan = await _plans.FirstOrDefaultAsync(planId) ?? throw new UserFriendlyException(L("PlanNotAvailable"));
            CheckHasReference(payment);
            if (string.IsNullOrEmpty(
                await SettingManager.GetSettingValueForApplicationAsync(AppSettingNames.PaymentInstructionsAr)))
            {
                throw new UserFriendlyException(L("PayContactUs"));
            }

            // The employee writes why less was accepted
            var reference = _paymentManager.Check(plan, payment with { Note = "-" }).Reference;
            if (await _payments.GetAll().AnyAsync(p => p.ReferenceNumber == reference))
            {
                throw new UserFriendlyException(L("PaymentReferenceUsed"));
            }

            if (doctor.TenantId == null)
            {
                _activationManager.CheckOnSale(plan);
                await _statusManager.ChangeAsync(application, ApplicationStatus.PaymentUnderReview);
            }
            else
            {
                var subscription = await _subscriptions.SingleAsync(s => s.TenantId == doctor.TenantId);
                await _activationManager.CheckRenewalAsync(subscription, plan);
            }

            var file = await _documentManager.SaveFileAsync(receipt, FileCategory.PlatformReceipt, doctor, userId);
            var request = new PaymentRequest
            {
                DoctorId = doctor.Id,
                PlanId = plan.Id,
                Months = payment.Months,
                Method = payment.Method,
                ReferenceNumber = reference,
                Amount = payment.Amount,
                PaidOn = payment.PaidOn,
                ReceiptFileId = file.Id
            };
            await _requests.InsertAndGetIdAsync(request);
            await _outbox.EnqueueAsync(
                StaffNotice.Type, new StaffNotice.Payload(Notices.PaymentToCheck, DoctorId: doctor.Id));

            return request;
        });
    }

    /// <summary>
    /// The money is there: records it, and opens the clinic or extends its time, all in one transaction.
    /// </summary>
    /// <param name="version">Of the request that the caller saw.</param>
    /// <param name="payment">What was received, which can differ from what the doctor wrote.</param>
    public Task ConfirmAsync(long id, byte[] version, PaymentDetails payment)
    {
        CheckHasReference(payment);

        return PlatformPaymentManager.ExplainAsync(L, () => ReviewAsync(id, version, async (doctor, application, request) =>
        {
            await _appLock.AcquireAsync(AppLockNames.Doctor(doctor.Id));
            var plan = await _plans.GetAsync(request.PlanId);
            var recorded = doctor.TenantId == null
                ? await _activationManager.OpenAsync(doctor, application, plan, payment)
                : await _activationManager.ExtendAsync(
                    doctor, await _subscriptions.SingleAsync(s => s.TenantId == doctor.TenantId), plan, payment);

            request.PaymentId = recorded.Id;
            Close(request, PaymentRequestStatus.Confirmed);
        }));
    }

    public Task RejectAsync(long id, byte[] version, string reason)
    {
        return ReviewAsync(id, version, async (doctor, application, request) =>
        {
            request.RejectReason = _statusManager.CheckReason(reason, true);
            Close(request, PaymentRequestStatus.Rejected);
            if (application.Status == ApplicationStatus.PaymentUnderReview)
            {
                await _statusManager.ChangeAsync(application, ApplicationStatus.Published);
            }

            await _outbox.EnqueueAsync(
                DoctorNotification.Type, new DoctorNotification.Payload(doctor.Id, DoctorMessage.PaymentRejected));
        });
    }

    // Without a reference, the same transfer could be sent and confirmed again
    private void CheckHasReference(PaymentDetails payment)
    {
        if (payment.Method is PlatformPaymentMethod.Cash or PlatformPaymentMethod.Free)
        {
            throw new UserFriendlyException(L("PaymentMethodNotAllowed"));
        }
    }

    private void Close(PaymentRequest request, PaymentRequestStatus status)
    {
        request.Status = status;
        request.ReviewedAt = Clock.Now;
        request.ReviewedByUserId = _session.GetUserId();
    }

    private async Task ReviewAsync(long id, byte[] version, Func<Doctor, DoctorApplication, PaymentRequest, Task> review)
    {
        int? doctorId;
        using (var unitOfWork = UnitOfWorkManager.Begin(TransactionScopeOption.RequiresNew))
        {
            doctorId = await _requests.GetAll().Where(r => r.Id == id).Select(r => (int?)r.DoctorId).FirstOrDefaultAsync();
            await unitOfWork.CompleteAsync();
        }

        await _applicationManager.ChangeForReviewAsync(
            doctorId ?? throw new EntityNotFoundException(typeof(PaymentRequest), id),
            async (doctor, application) =>
            {
                var request = await _requests.GetAsync(id);
                _applicationManager.CheckVersion(request.RowVersion, version);
                if (request.Status != PaymentRequestStatus.Pending)
                {
                    throw new UserFriendlyException(L("ReviewHasChanged"));
                }

                await review(doctor, application, request);
                return true;
            });
    }
}

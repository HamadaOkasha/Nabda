using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Doctors;
using Nabda.Timing;
using System;
using System.Threading.Tasks;

namespace Nabda.Subscriptions;

/// <param name="Note">Needed when less than the price was paid.</param>
public record PaymentDetails(
    int Months, PlatformPaymentMethod Method, string ReferenceNumber, decimal Amount, DateOnly PaidOn, string Note);

/// <summary>Always the whole payment.</summary>
public record RefundDetails(PlatformPaymentMethod Method, string ReferenceNumber, DateOnly RefundedOn, string Note);

/// <summary>Records what a doctor paid outside the system, and what was given back. The caller has checked the permission.</summary>
public class PlatformPaymentManager : DomainService
{
    private readonly IRepository<PlatformPayment, long> _payments;
    private readonly IRepository<PlatformRefund, long> _refunds;

    public PlatformPaymentManager(
        IRepository<PlatformPayment, long> payments, IRepository<PlatformRefund, long> refunds)
    {
        _payments = payments;
        _refunds = refunds;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <summary>True if saving was refused because the transfer has already been recorded.</summary>
    public static bool IsReferenceUsed(DbUpdateException exception)
    {
        return exception.InnerException?.Message.Contains("IX_PlatformPayments_ReferenceNumber") == true
               || exception.InnerException?.Message.Contains("IX_PlatformRefunds_ReferenceNumber") == true;
    }

    /// <summary>Runs work that records a payment, and says it if the transfer has already been recorded.</summary>
    internal static async Task ExplainAsync(Func<string, string> localize, Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (DbUpdateException exception) when (IsReferenceUsed(exception))
        {
            throw new UserFriendlyException(localize("PaymentReferenceUsed"));
        }
    }

    /// <summary>Refuses details that cannot be right.</summary>
    /// <param name="topUp">Added to the price of the months, for a clinic that moves to a more expensive plan.</param>
    /// <returns>The reference as it is stored, or null for a payment that has none.</returns>
    public (string Reference, decimal Expected, string Note) Check(
        SubscriptionPlan plan, PaymentDetails details, decimal topUp = 0)
    {
        if (!Enum.IsDefined(details.Method))
        {
            throw new UserFriendlyException(L("PaymentMethodNotAllowed"));
        }

        if (details.Months is < 1 or > PlatformPayment.MaxMonths)
        {
            throw new UserFriendlyException(L("PaymentMonthsOutOfRange", PlatformPayment.MaxMonths));
        }

        var isFree = details.Method == PlatformPaymentMethod.Free;
        if (details.Amount < 0 || details.Amount > SubscriptionPlan.MaxPrice * PlatformPayment.MaxMonths ||
            decimal.Round(details.Amount, 2) != details.Amount || isFree != (details.Amount == 0))
        {
            throw new UserFriendlyException(L("PaymentAmountInvalid"));
        }

        var today = EgyptTime.Today(Clock.Now);
        if (details.PaidOn > today || details.PaidOn < today.AddYears(-1))
        {
            throw new UserFriendlyException(L("PaymentDateInvalid"));
        }

        var reference = CheckReference(details.Method, details.ReferenceNumber);
        var expected = plan.MonthlyPrice * details.Months + topUp;
        var note = Clean(details.Note);
        if (details.Amount < expected && note == null)
        {
            throw new UserFriendlyException(L("PaymentNoteRequired"));
        }

        return (reference, expected, note);
    }

    public async Task<PlatformPayment> RecordAsync(
        int doctorId, SubscriptionPlan plan, PaymentDetails details, decimal topUp = 0)
    {
        var (reference, expected, note) = Check(plan, details, topUp);
        var payment = new PlatformPayment
        {
            DoctorId = doctorId,
            PlanId = plan.Id,
            Months = details.Months,
            Method = details.Method,
            ReferenceNumber = reference,
            Amount = details.Amount,
            ExpectedAmount = expected,
            PaidOn = details.PaidOn,
            Note = note
        };
        // Saved now, because the unique index has the last word on the reference
        await _payments.InsertAndGetIdAsync(payment);

        return payment;
    }

    /// <summary>Records that the whole of a payment was given back.</summary>
    public async Task<PlatformRefund> RecordRefundAsync(PlatformPayment payment, RefundDetails details)
    {
        if (!Enum.IsDefined(details.Method) || details.Method == PlatformPaymentMethod.Free)
        {
            throw new UserFriendlyException(L("PaymentMethodNotAllowed"));
        }

        if (details.RefundedOn > EgyptTime.Today(Clock.Now) || details.RefundedOn < payment.PaidOn)
        {
            throw new UserFriendlyException(L("RefundDateInvalid"));
        }

        var refund = new PlatformRefund
        {
            PlatformPaymentId = payment.Id,
            Amount = payment.Amount,
            Method = details.Method,
            ReferenceNumber = CheckReference(details.Method, details.ReferenceNumber),
            RefundedOn = details.RefundedOn,
            Note = Clean(details.Note)
        };
        await _refunds.InsertAndGetIdAsync(refund);

        return refund;
    }

    // Written as a licence number is, so that one transfer typed in two ways is still one
    private string CheckReference(PlatformPaymentMethod method, string referenceNumber)
    {
        if (method is PlatformPaymentMethod.Free or PlatformPaymentMethod.Cash)
        {
            return null;
        }

        var reference = LicenseNumbers.Normalize(referenceNumber);

        return reference == null || reference.Length > PlatformPayment.MaxReferenceNumberLength
            ? throw new UserFriendlyException(L("PaymentReferenceRequired"))
            : reference;
    }

    private static string Clean(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

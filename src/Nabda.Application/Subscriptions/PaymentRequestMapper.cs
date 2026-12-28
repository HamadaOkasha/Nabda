using Nabda.Subscriptions.Dto;

namespace Nabda.Subscriptions;

internal static class PaymentRequestMapper
{
    public static T Fill<T>(T dto, PaymentRequest request, SubscriptionPlan plan) where T : SentPaymentDto
    {
        dto.Status = request.Status;
        dto.PlanNameAr = plan.NameAr;
        dto.PlanNameEn = plan.Name;
        dto.Months = request.Months;
        dto.Method = request.Method;
        dto.ReferenceNumber = request.ReferenceNumber;
        dto.Amount = request.Amount;
        dto.PaidOn = request.PaidOn;
        dto.ReceiptFileId = request.ReceiptFileId;
        dto.SentAt = request.CreationTime;
        dto.RejectReason = request.RejectReason;

        return dto;
    }
}

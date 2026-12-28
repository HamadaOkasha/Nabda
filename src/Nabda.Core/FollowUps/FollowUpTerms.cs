using Nabda.Services;
using System;
using System.Collections.Generic;

namespace Nabda.FollowUps;

/// <summary>What counts for the follow-ups of one visit now.</summary>
/// <param name="Entitlement">What the patient was given: number, price, duration and payment.</param>
/// <param name="NeedsApproval">This and the rest are as the doctor has them today, because they are about the clinic.</param>
/// <param name="RecommendedOn">Advice of the doctor, in the record of the visit. It changes nothing.</param>
public record FollowUpTerms(
    FollowUpEntitlement Entitlement,
    bool NeedsApproval,
    bool OnlineBookingEnabled,
    IReadOnlyList<int> BranchIds,
    DateOnly? RecommendedOn)
{
    public DateOnly ValidUntil => Entitlement.ValidUntil;

    /// <summary>Makes a copy of the service into what is booked for a follow-up. Never a row that will be saved.</summary>
    public void ApplyTo(Service service)
    {
        service.Price = Entitlement.Price;
        service.DurationMinutes = Entitlement.DurationMinutes;
        service.BufferMinutes = Entitlement.BufferMinutes;
        service.PaymentPolicy = Entitlement.PaymentPolicy;
        service.DepositAmount = Entitlement.DepositAmount;
        service.NeedsApproval = NeedsApproval;
        service.BookingEnabled = OnlineBookingEnabled;
        // The patient keeps the right to it, also if the doctor takes no new patients for the service
        service.IsActive = true;
        // What a procedure asks was asked before the first visit
        service.Type = ServiceType.Consultation;
    }
}

/// <param name="Used">Those that are booked, done or missed. A cancelled one can be booked again.</param>
public record FollowUpStatus(FollowUpTerms Terms, int Used)
{
    public int Remaining => Math.Max(0, Terms.Entitlement.MaxCount - Used);

    public bool CanBook(DateOnly today) => Remaining > 0 && today <= Terms.ValidUntil;
}

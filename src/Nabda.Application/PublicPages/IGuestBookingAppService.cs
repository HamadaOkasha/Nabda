using Abp.Application.Services;
using Nabda.PublicPages.Dto;
using System;
using System.Threading.Tasks;

namespace Nabda.PublicPages;

/// <summary>
/// Booking without an account. A refusal is a <see cref="Abp.UI.UserFriendlyException"/> with a text for the patient.
/// </summary>
public interface IGuestBookingAppService : IApplicationService
{
    /// <returns>Null if the doctor cannot be booked online.</returns>
    Task<PublicTimesDto> GetTimesAsync(string slug, int branchId, int serviceId, DateOnly? from);

    /// <returns>Null if the time cannot be booked, or not any more.</returns>
    /// <param name="heldId">What the visitor keeps already, with its token: their own time is free for them.</param>
    Task<PublicOfferDto> FindOfferAsync(
        string slug, int branchId, int serviceId, string slot, Guid? heldId = null, string heldToken = null);

    /// <summary>Keeps the time for a few minutes and sends a code to the phone. Without the code nothing is kept.</summary>
    Task<HeldTimeDto> HoldAsync(HoldTimeDto input);

    Task<GuestCodeDto> SendAgainAsync(string slug, Guid publicId, string phone);

    Task<GuestCodeDto> SendBySmsAsync(string slug, Guid reference, string phone);

    /// <returns>The proof to confirm with, or null if the code is wrong or too old.</returns>
    Task<string> VerifyAsync(Guid reference, string phone, string code);

    /// <returns>The number of the appointment.</returns>
    Task<string> ConfirmAsync(ConfirmTimeDto input);

    /// <returns>The number, if the time has already become an appointment, and otherwise null.</returns>
    Task<string> FindConfirmedAsync(string slug, Guid publicId, string token);

    /// <summary>Gives the time back.</summary>
    Task ReleaseAsync(string slug, Guid publicId, string token);
}

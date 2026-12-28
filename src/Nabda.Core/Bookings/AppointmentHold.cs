using System;
using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;

namespace Nabda.Bookings;

/// <summary>A time kept for a patient while they finish booking it.</summary>
/// <remarks>
/// It takes its time only while <see cref="IsLive"/>, so no job has to clean up. Change it inside
/// <see cref="BookingTransaction"/> only: extending a hold without the lock could revive one whose time is gone.
/// </remarks>
public class AppointmentHold : BookedSlot
{
    public const int MaxPhoneLength = 20;

    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    /// <summary>From the verification of the phone, for making a transfer and uploading its receipt.</summary>
    public static readonly TimeSpan ExtendedLifetime = TimeSpan.FromMinutes(30);

    /// <summary>What the token is derived from, see <see cref="HoldTokens"/>.</summary>
    public Guid PublicId { get; set; }

    [Required]
    [StringLength(MaxPhoneLength)]
    public string Phone { get; set; }

    [Required]
    [StringLength(Authorization.Login.SecretToken.HashLength)]
    public string TokenHash { get; set; }

    public DateTime ExpiresAt { get; set; }

    public DateTime? ReleasedAt { get; set; }

    /// <summary>Set when the phone was proven and only the receipt is missing.</summary>
    public DateTime? ExtendedAt { get; set; }

    /// <summary>The rules of cancelling, as the patient read them. They go to the appointment.</summary>
    public int CancellationDeadlineHours { get; set; }

    public bool KeepDeposit { get; set; }

    /// <summary>Set when the hold became an appointment.</summary>
    public long? AppointmentId { get; set; }

    /// <summary>For queries: whether a hold takes its time at this moment, like <see cref="IsLive"/>.</summary>
    public static Expression<Func<AppointmentHold, bool>> LiveAt(DateTime now)
    {
        return h => h.AppointmentId == null && h.ReleasedAt == null && h.ExpiresAt > now;
    }

    public bool IsLive(DateTime now)
    {
        return AppointmentId == null && ReleasedAt == null && ExpiresAt > now;
    }

    public void Start(DateTime now)
    {
        ExpiresAt = now + Lifetime;
    }

    /// <summary>Works once, and only on a live hold.</summary>
    public bool TryExtendForReceipt(DateTime now)
    {
        if (!IsLive(now) || ExtendedAt != null)
        {
            return false;
        }

        ExtendedAt = now;
        ExpiresAt = now + ExtendedLifetime;
        return true;
    }

    public bool TryRelease(DateTime now)
    {
        if (!IsLive(now))
        {
            return false;
        }

        ReleasedAt = now;
        return true;
    }
}

using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Linq.Expressions;

namespace Nabda.Bookings;

public enum AppointmentStatus : byte
{
    Pending = 0,
    Confirmed = 1,
    ReschedulingPending = 2,
    Completed = 3,
    CancelledByDoctor = 4,
    CancelledByPatient = 5,
    NoShow = 6
}

public enum AppointmentPaymentStatus : byte
{
    Unpaid = 0,
    PendingVerification = 1,
    PartiallyPaid = 2,
    Paid = 3,
    PartiallyRefunded = 4,
    Refunded = 5
}

public enum AppointmentSource : byte
{
    Online = 1,
    Reception = 2,
    WalkIn = 3
}

public enum AppointmentType : byte
{
    Regular = 1,
    FollowUp = 2
}

/// <remarks>
/// The service's name, price, duration and policies are copies: later changes by the doctor do not affect them.
/// Change <see cref="Status"/> through <see cref="AppointmentManager"/> only, which keeps the history.
/// </remarks>
public class Appointment : BookedSlot
{
    public const int NumberLength = 8;
    public const int MaxLanguageLength = 5;

    /// <summary>How often a patient may move an appointment. The clinic may move it again.</summary>
    public const int MaxPatientReschedules = 1;

    /// <summary>Still to come for the patient, whether or not it has a time now.</summary>
    public static readonly IReadOnlyList<AppointmentStatus> OpenStatuses = new[]
    {
        AppointmentStatus.Pending, AppointmentStatus.Confirmed, AppointmentStatus.ReschedulingPending
    };

    /// <summary>An appointment in one of these takes its time. The others have given it back.</summary>
    public static readonly IReadOnlyList<AppointmentStatus> TimeTakingStatuses = new[]
    {
        AppointmentStatus.Pending, AppointmentStatus.Confirmed, AppointmentStatus.Completed
    };

    /// <summary>For queries: whether the status is one of <see cref="TimeTakingStatuses"/>.</summary>
    public static Expression<Func<Appointment, bool>> TakesTime { get; } = BuildTakesTime();

    /// <summary>For queries: whether the clinic still has money that it must give back.</summary>
    public static Expression<Func<Appointment, bool>> OwesRefund { get; } = a =>
        (a.PaymentStatus == AppointmentPaymentStatus.PartiallyPaid || a.PaymentStatus == AppointmentPaymentStatus.Paid ||
         a.PaymentStatus == AppointmentPaymentStatus.PartiallyRefunded) &&
        (a.Status == AppointmentStatus.CancelledByDoctor ||
         a.Status == AppointmentStatus.CancelledByPatient && !a.KeepsPayment ||
         a.Status == AppointmentStatus.NoShow && !a.KeepDeposit);

    /// <summary>Random, so that numbers cannot be guessed. Unique across the platform.</summary>
    [StringLength(NumberLength)]
    public string Number { get; set; }

    public long TenantPatientId { get; set; }

    /// <summary>Of the messages to the patient: "ar" or "en".</summary>
    [Required]
    [StringLength(MaxLanguageLength)]
    public string Language { get; set; } = "ar";

    public AppointmentStatus Status { get; set; }

    public AppointmentPaymentStatus PaymentStatus { get; set; }

    public AppointmentSource Source { get; set; }

    public AppointmentType Type { get; set; } = AppointmentType.Regular;

    [Required]
    [StringLength(Services.Service.MaxNameLength)]
    public string ServiceName { get; set; }

    /// <summary>
    /// What was added to the price, in Egyptian pounds: the sum of the charges that are not voided. Set by
    /// <see cref="Payments.AppointmentPaymentManager"/> only.
    /// </summary>
    public decimal ExtraCharges { get; set; }

    public int DurationMinutes { get; set; }

    public int BufferMinutes { get; set; }

    public int CancellationDeadlineHours { get; set; }

    /// <summary>What was paid is not given back after the deadline, as the patient was shown.</summary>
    public bool KeepDeposit { get; set; }

    /// <summary>It waits only for its deposit. Otherwise the doctor also has to approve it.</summary>
    public bool ConfirmWhenPaid { get; set; }

    /// <summary>It was cancelled for the patient after the deadline, and <see cref="KeepDeposit"/> applies.</summary>
    public bool KeepsPayment { get; set; }

    public int RescheduleCount { get; set; }

    /// <summary>When a reminder was sent for the time it has now.</summary>
    public DateTime? RemindedAt { get; set; }

    /// <summary>When the patient was reminded to book the follow-up of this visit.</summary>
    public DateTime? FollowUpRemindedAt { get; set; }

    /// <summary>
    /// When the clinic told the patient that the doctor will be away at the time it has now. Null if it did not yet.
    /// </summary>
    public DateTime? ContactedAt { get; set; }

    public long? ContactedByUserId { get; set; }

    public long? OriginalAppointmentId { get; set; }

    /// <summary>What the patient pays in all. Not for queries, which need the two columns.</summary>
    public decimal TotalPrice => Price + ExtraCharges;

    /// <summary>They came without an appointment. One that the clinic has moved since is an appointment like any other.</summary>
    public bool IsWalkIn => Source == AppointmentSource.WalkIn && StartUtc == null && RescheduleCount == 0;

    /// <summary>Whether the patient can still cancel or move it: no later than the hours that they were shown.</summary>
    /// <param name="startUtc">Its start, or the start of its session if it has no time.</param>
    public bool IsBeforeDeadline(DateTime startUtc, DateTime now)
    {
        return OpenStatuses.Contains(Status) && now <= startUtc.AddHours(-CancellationDeadlineHours) && now < startUtc;
    }

    private static Expression<Func<Appointment, bool>> BuildTakesTime()
    {
        var appointment = Expression.Parameter(typeof(Appointment), "a");
        var status = Expression.Property(appointment, nameof(Status));
        var any = TimeTakingStatuses
            .Select(s => (Expression)Expression.Equal(status, Expression.Constant(s)))
            .Aggregate(Expression.OrElse);

        return Expression.Lambda<Func<Appointment, bool>>(any, appointment);
    }
}

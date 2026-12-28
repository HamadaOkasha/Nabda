using Nabda.Authorization;
using Nabda.Bookings;
using Nabda.Doctors;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Nabda.Notifications;

/// <param name="Permissions">All of them are needed to see it.</param>
public record NoticeKind(string Name, params string[] Permissions);

/// <summary>
/// What can be told inside the portal and the account of a patient. A notice for the staff is saved under a name with one
/// or more kinds, and each reader gets the first one that their permissions allow today.
/// </summary>
public static class Notices
{
    private const string PatientPrefix = "Patient.";
    private const string DoctorPrefix = "Doctor.";

    public const string NewBooking = "NewBooking";

    /// <summary>A booking that came with a receipt.</summary>
    public const string NewPaidBooking = "NewPaidBooking";
    public const string NewReceipt = "NewReceipt";
    public const string MovedByPatient = "MovedByPatient";
    public const string CancelledByPatient = "CancelledByPatient";

    /// <summary>The patient cancelled, and what they paid has to go back.</summary>
    public const string CancelledWithRefund = "CancelledWithRefund";
    public const string ApplicationToReview = "ApplicationToReview";
    public const string DocumentToReview = "DocumentToReview";
    public const string ProfileChangeToReview = "ProfileChangeToReview";
    public const string PaymentToCheck = "PaymentToCheck";
    public const string FinalReviewWaiting = "FinalReviewWaiting";

    private static readonly NoticeKind Booking = new(NewBooking, PermissionNames.Clinic_Appointments_View);
    private static readonly NoticeKind Cancelled = new(CancelledByPatient, PermissionNames.Clinic_Appointments_View);
    private static readonly NoticeKind Receipt = new(
        NewReceipt, PermissionNames.Clinic_Payments_View, PermissionNames.Clinic_Payments_Verify);
    private static readonly NoticeKind Refund = new(
        "RefundAsked", PermissionNames.Clinic_Payments_View, PermissionNames.Clinic_Payments_Refund);

    public static readonly IReadOnlyDictionary<string, NoticeKind[]> OfClinic = new Dictionary<string, NoticeKind[]>
    {
        [NewBooking] = [Booking],
        [NewPaidBooking] = [Receipt, Booking],
        [NewReceipt] = [Receipt],
        [MovedByPatient] = [new NoticeKind(MovedByPatient, PermissionNames.Clinic_Appointments_View)],
        [CancelledByPatient] = [Cancelled],
        [CancelledWithRefund] = [Refund, Cancelled]
    };

    public static readonly IReadOnlyDictionary<string, NoticeKind[]> OfPlatform = new Dictionary<string, NoticeKind[]>
    {
        [ApplicationToReview] = [new NoticeKind(ApplicationToReview, PermissionNames.Platform_Doctors_ReviewLicense)],
        [DocumentToReview] = [new NoticeKind(DocumentToReview, PermissionNames.Platform_Doctors_ReviewLicense)],
        [ProfileChangeToReview] = [new NoticeKind(ProfileChangeToReview, PermissionNames.Platform_Doctors_ReviewLicense)],
        [PaymentToCheck] = [new NoticeKind(PaymentToCheck, PermissionNames.Platform_Payments_Confirm)],
        [FinalReviewWaiting] = [new NoticeKind(FinalReviewWaiting, PermissionNames.Platform_Doctors_Approve)]
    };

    /// <summary>For one person, so without a permission.</summary>
    public static readonly IReadOnlyList<string> OfPatient =
        Enum.GetNames<PatientMessage>().Select(m => PatientPrefix + m).ToList();

    public static readonly IReadOnlyList<string> OfDoctor =
        Enum.GetNames<DoctorMessage>().Select(m => DoctorPrefix + m).ToList();

    public static string For(PatientMessage message) => PatientPrefix + message;

    public static string For(DoctorMessage message) => DoctorPrefix + message;

    /// <summary>The key of its title in the language files.</summary>
    public static string TitleOf(string kind)
    {
        if (kind == For(PatientMessage.CancelledByPatient))
        {
            return "Notice_CancelledByYou"; // The other text is for the staff, who read it as "by the patient"
        }

        return kind.StartsWith(PatientPrefix, StringComparison.Ordinal)
            ? "MessageName_PatientMessage_" + kind[PatientPrefix.Length..]
            : kind.StartsWith(DoctorPrefix, StringComparison.Ordinal)
                ? "MessageName_DoctorMessage_" + kind[DoctorPrefix.Length..]
                : "Notice_" + kind;
    }
}

/// <summary>
/// What a notice is about, without words, because each reader has their own language. It never has the name or phone of a
/// patient, a service or a specialty.
/// </summary>
/// <param name="Number">Of the booking.</param>
/// <param name="Doctor">For patients and platform staff.</param>
/// <param name="TargetId">What it opens: the appointment, or the application for platform staff.</param>
public record NoticeData(
    string Number = null, DateOnly? Date = null, TimeOnly? Time = null, string Doctor = null,
    DocumentType? Document = null, long? TargetId = null)
{
    public string ToJson() => JsonSerializer.Serialize(this);

    public static NoticeData Parse(string json) => JsonSerializer.Deserialize<NoticeData>(json);
}

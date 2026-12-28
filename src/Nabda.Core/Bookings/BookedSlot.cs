using Abp.Domain.Entities.Auditing;
using Nabda.Data;
using Nabda.Scheduling;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Bookings;

/// <summary>What an appointment and a hold have in common: whose time they take, and which.</summary>
/// <remarks>
/// Clinic data. <see cref="DoctorId"/> is the clinic's doctor: the foreign keys to the branch, service and session
/// include it, so that a row cannot refer to another doctor's setup. <see cref="BookingTransaction"/> checks that the
/// doctor is the one of the tenant.
/// </remarks>
public abstract class BookedSlot : FullAuditedEntity<long>, IClinicData
{
    public int TenantId { get; set; }

    public int DoctorId { get; set; }

    public int BranchId { get; set; }

    public int ServiceId { get; set; }

    public int ScheduleSessionId { get; set; }

    /// <summary>The day the session starts. After midnight it is the day before <see cref="LocalDate"/>.</summary>
    public DateOnly SessionDate { get; set; }

    /// <summary>The Egypt date of the start, or the session date without one.</summary>
    public DateOnly LocalDate { get; set; }

    /// <summary>The times are null for daily capacity and walk-in bookings.</summary>
    public TimeOnly? StartTime { get; set; }

    public TimeOnly? EndTime { get; set; }

    public DateTime? StartUtc { get; set; }

    public DateTime? EndUtc { get; set; }

    /// <summary>End plus the buffer of the service.</summary>
    public DateTime? BlockedUntilUtc { get; set; }

    /// <summary>Counts against the places the session reserves for the clinic.</summary>
    public bool UsesReservedSlot { get; set; }

    /// <summary>Egyptian pounds, as shown to the patient.</summary>
    public decimal Price { get; set; }

    /// <summary>What the patient has to transfer before the clinic accepts an online booking. Mostly zero.</summary>
    public decimal DepositDue { get; set; }

    /// <summary>
    /// What the procedure asked when it was booked, as <see cref="Services.BookedProcedure"/> writes it. Null for a
    /// service that asks nothing.
    /// </summary>
    public string Requirements { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; }

    public SlotBooking ToSlotBooking()
    {
        return new SlotBooking(ScheduleSessionId, SessionDate, StartUtc, BlockedUntilUtc, UsesReservedSlot);
    }
}

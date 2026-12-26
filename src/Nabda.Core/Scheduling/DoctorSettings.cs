using Abp.Domain.Entities;
using Abp.Domain.Entities.Auditing;

namespace Nabda.Scheduling;

/// <summary>
/// Booking settings of a clinic, one row per tenant. The initial values apply until the row exists.
/// </summary>
public class DoctorSettings : FullAuditedEntity<int>, IMustHaveTenant
{
    public int TenantId { get; set; }

    public bool AutoConfirm { get; set; }

    public int MinNoticeMinutes { get; set; } = 60;

    public int MaxDaysAhead { get; set; } = 30;

    public int CancellationDeadlineHours { get; set; } = 6;

    public bool KeepDepositAfterDeadline { get; set; }

    public int LateAfterMinutes { get; set; } = 15;

    public bool BookingPaused { get; set; }

    public ScheduleError? GetError()
    {
        var valid = MinNoticeMinutes >= 0 && MaxDaysAhead >= 0 && LateAfterMinutes >= 0 &&
                    CancellationDeadlineHours >= 0 && CancellationDeadlineHours <= 48;

        return valid ? null : ScheduleError.SettingOutOfRange;
    }
}

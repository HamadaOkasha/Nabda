using Nabda.Scheduling;
using System;
using System.Globalization;

namespace Nabda.PublicPages.Guests;

/// <summary>
/// A time as one short text, for a link or a button. It is only what the visitor asks for: whether it can be booked is
/// decided when it is.
/// </summary>
public record SlotCode(int ScheduleSessionId, DateOnly SessionDate, DateTime? StartUtc)
{
    private const string DateFormat = "yyyyMMdd";
    private const string TimeFormat = "yyyyMMddHHmm";

    public static SlotCode Of(Slot slot) => new(slot.ScheduleSessionId, slot.SessionDate, slot.StartUtc);

    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"{ScheduleSessionId}-{SessionDate.ToString(DateFormat, CultureInfo.InvariantCulture)}-") +
            StartUtc?.ToString(TimeFormat, CultureInfo.InvariantCulture);
    }

    /// <returns>Null if it is not a code.</returns>
    public static SlotCode Parse(string text)
    {
        var parts = (text ?? "").Split('-');
        if (parts.Length != 3 ||
            !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var sessionId) ||
            !DateOnly.TryParseExact(parts[1], DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return null;
        }

        if (parts[2] == "")
        {
            return new SlotCode(sessionId, date, null);
        }

        return DateTime.TryParseExact(parts[2], TimeFormat, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var start)
            ? new SlotCode(sessionId, date, start)
            : null;
    }
}

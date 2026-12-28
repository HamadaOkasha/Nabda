using System;
using System.Threading.Tasks;

namespace Nabda.Bookings;

/// <summary>
/// Something that was done while the clinic had no internet, and is done again here. The rules are the same as always,
/// but they look at the time when it was done.
/// </summary>
/// <param name="At">When it was done.</param>
/// <param name="OnlyClinicPlaces">
/// A booking takes one of the places that are kept for the clinic, or none: patients could book the others meanwhile.
/// </param>
/// <param name="SaveResult">
/// Runs with the result of the work, in its transaction: both are saved, or neither. May run again after a deadlock.
/// </param>
public record Replay(DateTime At, bool OnlyClinicPlaces = false, Func<object, Task> SaveResult = null);

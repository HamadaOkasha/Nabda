using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nabda.Bookings;

/// <summary>Which appointments a change of the setup touches. The booking implements it.</summary>
public interface IAffectedAppointments
{
    /// <summary>
    /// The IDs of the future appointments that are still active, of this doctor's branch, service, or both together.
    /// Called under the doctor's exclusive lock. At least one of the two is given.
    /// </summary>
    Task<IReadOnlyList<long>> GetFutureAsync(int? branchId, int? serviceId);

    /// <summary>The same for any part of the setup, such as a session, or a leave that is about to be saved.</summary>
    Task<IReadOnlyList<long>> GetFutureAsync(AppointmentScope scope);

    /// <summary>
    /// Whether the session has an appointment to come, or one of today or yesterday that is not finished: the patient may
    /// still be waiting after the end.
    /// </summary>
    Task<bool> HasUnfinishedAsync(int scheduleSessionId);

    /// <summary>
    /// A leave that takes these appointments is about to be saved. Whom the clinic told about an earlier leave, which is
    /// gone since, has to be told again.
    /// </summary>
    Task ForgetContactedAsync(IReadOnlyList<long> appointmentIds);
}

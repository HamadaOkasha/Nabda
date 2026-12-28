namespace Nabda.Locking;

public static class AppLockNames
{
    /// <summary>Shared for bookings, exclusive for changes of the doctor's setup.</summary>
    public static string Doctor(int doctorId) => $"Doctor:{doctorId}";

    /// <summary>The follow-ups of one visit. After the locks of a booking.</summary>
    public static string FollowUp(long originalAppointmentId) => $"FollowUp:{originalAppointmentId}";

    /// <summary>The patients and bookings of one phone number, in every clinic. After the locks of a booking.</summary>
    public static string PatientPhone(string phone) => $"Patient:{phone}";

    /// <summary>The numbers a clinic gives its patients. After <see cref="PatientPhone"/>.</summary>
    public static string PatientNumbers(int tenantId) => $"Patients:{tenantId}";

    /// <summary>The patients who are in a clinic now. After the locks of a booking.</summary>
    public static string Queue(int tenantId) => $"Queue:{tenantId}";

    /// <summary>What a doctor writes about one patient. Taken alone.</summary>
    public static string Medical(long tenantPatientId) => $"Medical:{tenantPatientId}";

    /// <summary>The browsers that may work offline. Taken alone.</summary>
    public static string Devices(int tenantId) => $"Devices:{tenantId}";

    /// <summary>Shared to start using a geographic unit, exclusive to delete it.</summary>
    public static string GeoUnit(int geoUnitId) => $"GeoUnit:{geoUnitId}";
}

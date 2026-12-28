using System;

namespace Nabda.Patients;

public static class PatientAge
{
    public const int Max = 130;

    /// <returns>Whole years, or null if the birthday is not known.</returns>
    public static int? On(DateOnly? dateOfBirth, DateOnly day)
    {
        if (dateOfBirth == null || dateOfBirth > day)
        {
            return null;
        }

        var years = day.Year - dateOfBirth.Value.Year;

        return dateOfBirth.Value.AddYears(years) > day ? years - 1 : years;
    }
}

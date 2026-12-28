using System.Collections.Generic;

namespace Nabda.Authorization;

public static class ClinicPermissions
{
    /// <summary>
    /// The permissions a doctor can give to a receptionist. All other clinic permissions are for doctors only.
    /// </summary>
    public static readonly IReadOnlyList<string> ForReceptionists = new[]
    {
        PermissionNames.Clinic_Appointments_View,
        PermissionNames.Clinic_Appointments_Create,
        PermissionNames.Clinic_Appointments_Edit,
        PermissionNames.Clinic_Appointments_Confirm,
        PermissionNames.Clinic_Appointments_Cancel,
        PermissionNames.Clinic_Patients_View,
        PermissionNames.Clinic_Patients_Edit,
        PermissionNames.Clinic_Payments_View,
        PermissionNames.Clinic_Payments_Verify,
        PermissionNames.Clinic_Queue,
        PermissionNames.Clinic_Medical_View
    };
}

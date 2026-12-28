using Nabda.Authorization;
using System.Collections.Generic;

namespace Nabda.Staff;

public static class StaffPermissions
{
    /// <summary>What a doctor can give to a receptionist. Everything else in a clinic is for the doctor only.</summary>
    public static readonly IReadOnlyList<string> Grantable = new[]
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

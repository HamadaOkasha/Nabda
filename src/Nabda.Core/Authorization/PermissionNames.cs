namespace Nabda.Authorization;

public static class PermissionNames
{
    // Platform (host side)
    public const string Platform_Dashboard = "Platform.Dashboard";
    public const string Platform_Doctors = "Platform.Doctors";
    public const string Platform_Doctors_ReviewLicense = "Platform.Doctors.ReviewLicense";
    public const string Platform_Doctors_Approve = "Platform.Doctors.Approve";
    public const string Platform_Doctors_Hide = "Platform.Doctors.Hide";
    public const string Platform_Tenants = "Platform.Tenants";
    public const string Platform_Plans = "Platform.Plans";
    public const string Platform_Payments = "Platform.Payments";
    public const string Platform_Payments_Confirm = "Platform.Payments.Confirm";
    public const string Platform_Refunds = "Platform.Refunds";
    public const string Platform_Specialties = "Platform.Specialties";
    public const string Platform_Geography = "Platform.Geography";
    public const string Platform_Reports = "Platform.Reports";
    public const string Platform_AuditLogs = "Platform.AuditLogs";
    public const string Platform_Settings = "Platform.Settings";
    public const string Platform_NotificationTemplates = "Platform.NotificationTemplates";
    public const string Platform_Monitoring = "Platform.Monitoring";
    public const string Platform_Privacy = "Platform.Privacy";

    // Clinic (tenant side)
    public const string Clinic_Settings = "Clinic.Settings";
    public const string Clinic_Branches = "Clinic.Branches";
    public const string Clinic_Services = "Clinic.Services";
    public const string Clinic_Schedule = "Clinic.Schedule";
    public const string Clinic_Staff = "Clinic.Staff";
    public const string Clinic_Subscription = "Clinic.Subscription";
    /// <summary>The browsers that may work offline.</summary>
    public const string Clinic_Devices = "Clinic.Devices";
    public const string Clinic_Reports = "Clinic.Reports";
    public const string Clinic_Payments_Refund = "Clinic.Payments.Refund";
    public const string Clinic_Appointments_View = "Clinic.Appointments.View";
    public const string Clinic_Appointments_Create = "Clinic.Appointments.Create";
    public const string Clinic_Appointments_Edit = "Clinic.Appointments.Edit";
    public const string Clinic_Appointments_Confirm = "Clinic.Appointments.Confirm";
    public const string Clinic_Appointments_Cancel = "Clinic.Appointments.Cancel";
    public const string Clinic_Patients_View = "Clinic.Patients.View";
    public const string Clinic_Patients_Edit = "Clinic.Patients.Edit";
    public const string Clinic_Medical_View = "Clinic.Medical.View";
    public const string Clinic_Medical_Edit = "Clinic.Medical.Edit";
    public const string Clinic_Payments_View = "Clinic.Payments.View";
    public const string Clinic_Payments_Verify = "Clinic.Payments.Verify";
    public const string Clinic_Queue = "Clinic.Queue";

    // Template screens, host side only
    public const string Pages_Tenants = "Pages.Tenants";

    public const string Pages_Users = "Pages.Users";
    public const string Pages_Users_Activation = "Pages.Users.Activation";

    public const string Pages_Roles = "Pages.Roles";
}

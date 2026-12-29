using Abp.Authorization;
using Abp.Localization;
using Abp.MultiTenancy;

namespace Nabda.Authorization;

public class NabdaAuthorizationProvider : AuthorizationProvider
{
    public override void SetPermissions(IPermissionDefinitionContext context)
    {
        CreatePlatformPermission(context, PermissionNames.Platform_Dashboard);
        CreatePlatformPermission(context, PermissionNames.Platform_Doctors);
        CreatePlatformPermission(context, PermissionNames.Platform_Doctors_ReviewLicense);
        CreatePlatformPermission(context, PermissionNames.Platform_Doctors_Approve);
        CreatePlatformPermission(context, PermissionNames.Platform_Doctors_Hide);
        CreatePlatformPermission(context, PermissionNames.Platform_Tenants);
        CreatePlatformPermission(context, PermissionNames.Platform_Plans);
        CreatePlatformPermission(context, PermissionNames.Platform_Payments);
        CreatePlatformPermission(context, PermissionNames.Platform_Payments_Confirm);
        CreatePlatformPermission(context, PermissionNames.Platform_Refunds);
        CreatePlatformPermission(context, PermissionNames.Platform_Specialties);
        CreatePlatformPermission(context, PermissionNames.Platform_Geography);
        CreatePlatformPermission(context, PermissionNames.Platform_Reports);
        CreatePlatformPermission(context, PermissionNames.Platform_AuditLogs);
        CreatePlatformPermission(context, PermissionNames.Platform_Settings);
        CreatePlatformPermission(context, PermissionNames.Platform_NotificationTemplates);
        CreatePlatformPermission(context, PermissionNames.Platform_Monitoring);
        CreatePlatformPermission(context, PermissionNames.Platform_Privacy);

        CreateClinicPermission(context, PermissionNames.Clinic_Settings);
        CreateClinicPermission(context, PermissionNames.Clinic_Branches);
        CreateClinicPermission(context, PermissionNames.Clinic_Services);
        CreateClinicPermission(context, PermissionNames.Clinic_Schedule);
        CreateClinicPermission(context, PermissionNames.Clinic_Staff);
        CreateClinicPermission(context, PermissionNames.Clinic_Subscription);
        CreateClinicPermission(context, PermissionNames.Clinic_Devices);
        CreateClinicPermission(context, PermissionNames.Clinic_Reports);
        CreateClinicPermission(context, PermissionNames.Clinic_Payments_Refund);
        CreateClinicPermission(context, PermissionNames.Clinic_Appointments_View);
        CreateClinicPermission(context, PermissionNames.Clinic_Appointments_Create);
        CreateClinicPermission(context, PermissionNames.Clinic_Appointments_Edit);
        CreateClinicPermission(context, PermissionNames.Clinic_Appointments_Confirm);
        CreateClinicPermission(context, PermissionNames.Clinic_Appointments_Cancel);
        CreateClinicPermission(context, PermissionNames.Clinic_Patients_View);
        CreateClinicPermission(context, PermissionNames.Clinic_Patients_Edit);
        CreateClinicPermission(context, PermissionNames.Clinic_Medical_View);
        CreateClinicPermission(context, PermissionNames.Clinic_Medical_Edit);
        CreateClinicPermission(context, PermissionNames.Clinic_Payments_View);
        CreateClinicPermission(context, PermissionNames.Clinic_Payments_Verify);
        CreateClinicPermission(context, PermissionNames.Clinic_Queue);

        context.CreatePermission(PermissionNames.Pages_Users, L("Users"), multiTenancySides: MultiTenancySides.Host);
        context.CreatePermission(PermissionNames.Pages_Users_Activation, L("UsersActivation"), multiTenancySides: MultiTenancySides.Host);
        context.CreatePermission(PermissionNames.Pages_Roles, L("Roles"), multiTenancySides: MultiTenancySides.Host);
        context.CreatePermission(PermissionNames.Pages_Tenants, L("Tenants"), multiTenancySides: MultiTenancySides.Host);
    }

    private static void CreatePlatformPermission(IPermissionDefinitionContext context, string name)
    {
        context.CreatePermission(name, L(name), multiTenancySides: MultiTenancySides.Host);
    }

    private static void CreateClinicPermission(IPermissionDefinitionContext context, string name)
    {
        context.CreatePermission(name, L(name), multiTenancySides: MultiTenancySides.Tenant);
    }

    private static ILocalizableString L(string name)
    {
        return new LocalizableString(name, NabdaConsts.LocalizationSourceName);
    }
}

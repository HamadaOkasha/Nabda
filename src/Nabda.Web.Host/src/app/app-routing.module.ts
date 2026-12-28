import { NgModule } from '@angular/core';
import { RouterModule } from '@angular/router';
import { AppRouteGuard } from '@shared/auth/auth-route-guard';
import { AppComponent } from './app.component';
import { CLINICS_PERMISSIONS, OFFLINE_PERMISSIONS } from './layout/app-menu';

@NgModule({
    imports: [
        RouterModule.forChild([
            {
                path: '',
                component: AppComponent,
                children: [
                    {
                        path: 'home',
                        loadChildren: () => import('./home/home.module').then((m) => m.HomeModule),
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'users',
                        loadChildren: () => import('./users/users.module').then((m) => m.UsersModule),
                        data: { permission: 'Pages.Users' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'roles',
                        loadChildren: () => import('./roles/roles.module').then((m) => m.RolesModule),
                        data: { permission: 'Pages.Roles' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'tenants',
                        loadChildren: () => import('./tenants/tenants.module').then((m) => m.TenantsModule),
                        data: { permission: 'Pages.Tenants' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'queue',
                        loadComponent: () => import('./queue/queue.component').then((m) => m.QueueComponent),
                        data: { permission: 'Clinic.Queue' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'appointments',
                        loadComponent: () =>
                            import('./appointments/appointments.component').then((m) => m.AppointmentsComponent),
                        data: { permission: 'Clinic.Appointments.View' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'appointments/doctor-away',
                        loadComponent: () =>
                            import('./appointments/doctor-away.component').then((m) => m.DoctorAwayComponent),
                        data: { permission: 'Clinic.Appointments.View' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'absences',
                        loadComponent: () => import('./absences/absences.component').then((m) => m.AbsencesComponent),
                        data: { permission: 'Clinic.Schedule' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'absences/:id',
                        loadComponent: () => import('./absences/absence.component').then((m) => m.AbsenceComponent),
                        data: { permission: 'Clinic.Schedule' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'devices',
                        loadComponent: () => import('./devices/devices.component').then((m) => m.DevicesComponent),
                        data: { permission: OFFLINE_PERMISSIONS },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'sync-conflicts',
                        loadComponent: () =>
                            import('./sync-conflicts/sync-conflicts.component').then((m) => m.SyncConflictsComponent),
                        data: { permission: OFFLINE_PERMISSIONS },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'patients',
                        loadComponent: () => import('./patients/patients.component').then((m) => m.PatientsComponent),
                        data: { permission: 'Clinic.Patients.View' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'patients/:id',
                        loadComponent: () => import('./patients/patient.component').then((m) => m.PatientComponent),
                        data: { permission: 'Clinic.Patients.View' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'payments',
                        loadComponent: () =>
                            import('./payments/clinic-payments.component').then((m) => m.ClinicPaymentsComponent),
                        data: { permission: 'Clinic.Payments.View' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'report',
                        loadComponent: () =>
                            import('./reports/monthly-report.component').then((m) => m.MonthlyReportComponent),
                        data: { permission: 'Clinic.Reports' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'application',
                        loadComponent: () =>
                            import('./application/application.component').then((m) => m.ApplicationComponent),
                        data: { forApplicant: true, permission: 'Clinic.Settings' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'setup/branches',
                        loadComponent: () => import('./setup/branches.component').then((m) => m.BranchesComponent),
                        data: { forApplicant: true, permission: 'Clinic.Branches' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'setup/services',
                        loadComponent: () => import('./setup/services.component').then((m) => m.ServicesComponent),
                        data: { forApplicant: true, permission: 'Clinic.Services' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'setup/hours',
                        loadComponent: () => import('./setup/schedule.component').then((m) => m.ScheduleComponent),
                        data: { forApplicant: true, permission: 'Clinic.Schedule' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'setup/page',
                        loadComponent: () => import('./setup/doctor-page.component').then((m) => m.DoctorPageComponent),
                        data: { forApplicant: true, permission: 'Clinic.Branches' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'setup/staff',
                        loadComponent: () => import('./setup/staff.component').then((m) => m.StaffComponent),
                        data: { permission: 'Clinic.Staff' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'setup/booking',
                        loadComponent: () =>
                            import('./setup/clinic-settings.component').then((m) => m.ClinicSettingsComponent),
                        data: { permission: 'Clinic.Settings' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'setup/subscription',
                        loadComponent: () =>
                            import('./setup/subscription.component').then((m) => m.SubscriptionComponent),
                        data: { permission: 'Clinic.Subscription' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'platform/reviews',
                        loadComponent: () => import('./platform/reviews.component').then((m) => m.ReviewsComponent),
                        data: { permission: 'Platform.Doctors.ReviewLicense' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'platform/reviews/:id',
                        loadComponent: () => import('./platform/review.component').then((m) => m.ReviewComponent),
                        data: { permission: 'Platform.Doctors.ReviewLicense' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'platform/clinics',
                        loadComponent: () => import('./platform/clinics.component').then((m) => m.ClinicsComponent),
                        data: { permission: CLINICS_PERMISSIONS },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'platform/payments',
                        loadComponent: () => import('./platform/payments.component').then((m) => m.PaymentsComponent),
                        data: { permission: 'Platform.Payments.Confirm' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'platform/reports',
                        loadComponent: () => import('./platform/reports.component').then((m) => m.ReportsComponent),
                        data: { permission: 'Platform.Doctors.Hide' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'platform/plans',
                        loadComponent: () => import('./platform/plans.component').then((m) => m.PlansComponent),
                        data: { permission: 'Platform.Plans' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'platform/specialties',
                        loadComponent: () =>
                            import('./platform/specialties.component').then((m) => m.SpecialtiesComponent),
                        data: { permission: 'Platform.Specialties' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'platform/areas',
                        loadComponent: () => import('./platform/areas.component').then((m) => m.AreasComponent),
                        data: { permission: 'Platform.Geography' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'platform/messages',
                        loadComponent: () =>
                            import('./platform/message-texts.component').then((m) => m.MessageTextsComponent),
                        data: { permission: 'Platform.NotificationTemplates' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'platform/revenue',
                        loadComponent: () => import('./platform/revenue.component').then((m) => m.RevenueComponent),
                        data: { permission: 'Platform.Reports' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'platform/privacy',
                        loadComponent: () => import('./platform/privacy.component').then((m) => m.PrivacyComponent),
                        data: { permission: 'Platform.Privacy' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'platform/audit',
                        loadComponent: () => import('./platform/audit-log.component').then((m) => m.AuditLogComponent),
                        data: { permission: 'Platform.AuditLogs' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'platform/status',
                        loadComponent: () =>
                            import('./platform/system-status.component').then((m) => m.SystemStatusComponent),
                        data: { permission: 'Platform.Monitoring' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'platform/settings',
                        loadComponent: () =>
                            import('./platform/platform-settings.component').then((m) => m.PlatformSettingsComponent),
                        data: { permission: 'Platform.Settings' },
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'notifications',
                        loadComponent: () =>
                            import('./notifications/notifications.component').then((m) => m.NotificationsComponent),
                        canActivate: [AppRouteGuard],
                    },
                    {
                        path: 'update-password',
                        loadComponent: () =>
                            import('./users/change-password/change-password.component').then(
                                (m) => m.ChangePasswordComponent
                            ),
                        canActivate: [AppRouteGuard],
                    },
                ],
            },
        ]),
    ],
    exports: [RouterModule],
})
export class AppRoutingModule {}

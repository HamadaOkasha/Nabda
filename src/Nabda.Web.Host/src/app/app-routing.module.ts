import { NgModule } from '@angular/core';
import { RouterModule } from '@angular/router';
import { AppRouteGuard } from '@shared/auth/auth-route-guard';
import { AppComponent } from './app.component';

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
                        path: 'patients',
                        loadComponent: () => import('./patients/patients.component').then((m) => m.PatientsComponent),
                        data: { permission: 'Clinic.Patients.View' },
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

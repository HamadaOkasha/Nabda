import { inject, Injectable } from '@angular/core';
import { LocalizationService, PermissionCheckerService } from 'abp-ng2-module';
import { AppConsts } from '@shared/AppConsts';
import { isAnyGranted } from '@shared/auth/is-any-granted';
import { MenuItem } from '@shared/layout/menu-item';
import { AppSessionService } from '@shared/session/app-session.service';

/** Each of them does one step of opening a clinic. */
export const CLINICS_PERMISSIONS = [
    'Platform.Payments',
    'Platform.Payments.Confirm',
    'Platform.Doctors.Approve',
    'Platform.Doctors.Hide',
    'Platform.Refunds',
    'Platform.Tenants',
];

/** Whoever works with the queue or the appointments can go on without internet. */
export const OFFLINE_PERMISSIONS = ['Clinic.Queue', 'Clinic.Appointments.View'];

/** The pages of the portal, for the side menu and the home page. */
@Injectable({ providedIn: 'root' })
export class AppMenu {
    private readonly permission = inject(PermissionCheckerService);
    private readonly localization = inject(LocalizationService);
    private readonly session = inject(AppSessionService);

    getItems(): MenuItem[] {
        return [
            new MenuItem(this.text('Dashboard'), '/app/home', 'fas fa-home'),
            ...this.section('MenuDailyWork', [
                new MenuItem(this.text('TodayQueue'), '/app/queue', 'fas fa-list-ol', 'Clinic.Queue'),
                new MenuItem(
                    this.text('Appointments'),
                    '/app/appointments',
                    'fas fa-calendar-alt',
                    'Clinic.Appointments.View'
                ),
                new MenuItem(this.text('Patients'), '/app/patients', 'fas fa-user-injured', 'Clinic.Patients.View'),
                new MenuItem(this.text('PatientPayments'), '/app/payments', 'fas fa-receipt', 'Clinic.Payments.View'),
                new MenuItem(this.text('EmergencyAbsences'), '/app/absences', 'fas fa-user-clock', 'Clinic.Schedule'),
            ]),
            ...this.section('MenuManagement', [
                new MenuItem(this.text('MonthlyReport'), '/app/report', 'fas fa-chart-bar', 'Clinic.Reports'),
                new MenuItem(this.text('OfflineShort'), '', 'fas fa-plug', null, [
                    new MenuItem(
                        this.text('WorkOffline'),
                        '/app/devices',
                        'fas fa-laptop-medical',
                        OFFLINE_PERMISSIONS
                    ),
                    new MenuItem(
                        this.text('SyncConflicts'),
                        '/app/sync-conflicts',
                        'fas fa-exclamation-triangle',
                        OFFLINE_PERMISSIONS
                    ),
                ]),
                new MenuItem(
                    this.text('MyApplication'),
                    '/app/application',
                    'fas fa-id-card',
                    'Clinic.Settings',
                    null,
                    true
                ),
                new MenuItem(this.text('ClinicSetup'), '', 'fas fa-cog', null, [
                    new MenuItem(
                        this.text('Branches'),
                        '/app/setup/branches',
                        'fas fa-map-marker-alt',
                        'Clinic.Branches',
                        null,
                        true
                    ),
                    new MenuItem(
                        this.text('Services'),
                        '/app/setup/services',
                        'fas fa-stethoscope',
                        'Clinic.Services',
                        null,
                        true
                    ),
                    new MenuItem(
                        this.text('WorkingHours'),
                        '/app/setup/hours',
                        'fas fa-clock',
                        'Clinic.Schedule',
                        null,
                        true
                    ),
                    new MenuItem(
                        this.text('MyPage'),
                        '/app/setup/page',
                        'fas fa-qrcode',
                        'Clinic.Branches',
                        null,
                        true
                    ),
                    new MenuItem(this.text('Staff'), '/app/setup/staff', 'fas fa-user-friends', 'Clinic.Staff'),
                    new MenuItem(
                        this.text('BookingSettings'),
                        '/app/setup/booking',
                        'fas fa-sliders-h',
                        'Clinic.Settings'
                    ),
                    new MenuItem(
                        this.text('Subscription'),
                        '/app/setup/subscription',
                        'fas fa-credit-card',
                        'Clinic.Subscription'
                    ),
                ]),
                new MenuItem(this.text('Platform'), '', 'fas fa-briefcase-medical', null, [
                    new MenuItem(
                        this.text('WaitingReviews'),
                        '/app/platform/reviews',
                        'fas fa-clipboard-check',
                        'Platform.Doctors.ReviewLicense'
                    ),
                    new MenuItem(this.text('Clinics'), '/app/platform/clinics', 'fas fa-hospital', CLINICS_PERMISSIONS),
                    new MenuItem(
                        this.text('PaymentRequests'),
                        '/app/platform/payments',
                        'fas fa-receipt',
                        'Platform.Payments.Confirm'
                    ),
                    new MenuItem(
                        this.text('PageReports'),
                        '/app/platform/reports',
                        'fas fa-flag',
                        'Platform.Doctors.Hide'
                    ),
                    new MenuItem(this.text('Plans'), '/app/platform/plans', 'fas fa-tags', 'Platform.Plans'),
                    new MenuItem(
                        this.text('Specialties'),
                        '/app/platform/specialties',
                        'fas fa-heartbeat',
                        'Platform.Specialties'
                    ),
                    new MenuItem(this.text('Areas'), '/app/platform/areas', 'fas fa-map', 'Platform.Geography'),
                    new MenuItem(
                        this.text('MessageTexts'),
                        '/app/platform/messages',
                        'fas fa-comment-dots',
                        'Platform.NotificationTemplates'
                    ),
                    new MenuItem(
                        this.text('RevenueReport'),
                        '/app/platform/revenue',
                        'fas fa-coins',
                        'Platform.Reports'
                    ),
                    new MenuItem(
                        this.text('Privacy'),
                        '/app/platform/privacy',
                        'fas fa-user-shield',
                        'Platform.Privacy'
                    ),
                    new MenuItem(this.text('AuditLog'), '/app/platform/audit', 'fas fa-history', 'Platform.AuditLogs'),
                    new MenuItem(
                        this.text('SystemStatus'),
                        '/app/platform/status',
                        'fas fa-heartbeat',
                        'Platform.Monitoring'
                    ),
                    new MenuItem(
                        this.text('PlatformSettings'),
                        '/app/platform/settings',
                        'fas fa-sliders-h',
                        'Platform.Settings'
                    ),
                ]),
                new MenuItem(this.text('Roles'), '/app/roles', 'fas fa-theater-masks', 'Pages.Roles'),
                new MenuItem(this.text('Tenants'), '/app/tenants', 'fas fa-user-md', 'Pages.Tenants'),
                new MenuItem(this.text('Users'), '/app/users', 'fas fa-users', 'Pages.Users'),
            ]),
        ];
    }

    isVisible(item: MenuItem): boolean {
        if (item.children) {
            return item.children.some((child) => this.isVisible(child));
        }
        if (item.forApplicant && this.session.isApplicant) {
            return true;
        }
        if (!item.permissionName) {
            return true;
        }
        return isAnyGranted(this.permission, item.permissionName);
    }

    /** The pages that this user can open, without the groups they are in. */
    getLinks(items: MenuItem[] = this.getItems(), links: MenuItem[] = []): MenuItem[] {
        items
            .filter((item) => this.isVisible(item))
            .forEach((item) => {
                if (item.children) {
                    this.getLinks(item.children, links);
                } else if (item.route) {
                    links.push(item);
                }
            });
        return links;
    }

    private section(title: string, items: MenuItem[]): MenuItem[] {
        items.forEach((item) => (item.section = this.text(title)));
        return items;
    }

    private text(key: string): string {
        return this.localization.localize(key, AppConsts.localization.defaultLocalizationSourceName);
    }
}

import { DecimalPipe } from '@angular/common';
import {
    ChangeDetectionStrategy,
    Component,
    computed,
    DestroyRef,
    inject,
    Injector,
    OnInit,
    signal,
    WritableSignal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { map } from 'rxjs/operators';
import { AppComponentBase } from '@shared/app-component-base';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PulseLoaderComponent } from '@shared/components/loader/pulse-loader.component';
import { TableStatusComponent } from '@shared/components/loader/table-status.component';
import { addDays, today } from '@shared/helpers/dates';
import { MenuItem } from '@shared/layout/menu-item';
import { DayPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    ClinicActivationServiceProxy,
    ClinicDashboardDto,
    DashboardServiceProxy,
    DoctorReviewServiceProxy,
    PatientServiceProxy,
    PlanCountDto,
    PlatformDashboardDto,
    PlatformDashboardServiceProxy,
    QueueServiceProxy,
    TenantServiceProxy,
    UserServiceProxy,
} from '@shared/service-proxies/service-proxies';
import { AppMenu } from '../layout/app-menu';

type Count = number | 'loading' | 'failed';

interface Figure {
    label: string;
    value: string | number;
    link?: string;
    query?: Record<string, string | number>;
}

interface FigureGroup {
    title: string;
    figures: Figure[];
}

interface CountCard {
    link: MenuItem;
    count: WritableSignal<Count>;
}

/**
 * The figures of the clinic or of Nabda, and the way to every page the user can open.
 * A doctor without a clinic yet goes on with their application.
 */
@Component({
    templateUrl: './home.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [DayPipe, DecimalPipe, LocalizePipe, PulseLoaderComponent, RouterLink, TableStatusComponent],
})
export class HomeComponent extends AppComponentBase implements OnInit {
    readonly today = today();
    readonly cards: CountCard[];
    /** The pages without a count. */
    readonly links: MenuItem[];
    readonly groups = signal<FigureGroup[] | 'loading' | 'failed'>([]);
    readonly plans = signal<PlanCountDto[]>([]);
    /** Appointments that the doctor will not be there for. */
    readonly withoutDoctor = signal(0);
    readonly loading = computed(
        () => this.groups() === 'loading' || this.cards.some((card) => card.count() === 'loading')
    );
    readonly failed = computed(
        () => this.groups() === 'failed' || this.cards.some((card) => card.count() === 'failed')
    );
    readonly isArabic = abp.localization.currentLanguage.name === 'ar';

    private readonly router = inject(Router);
    private readonly destroyRef = inject(DestroyRef);
    private readonly reviews = inject(DoctorReviewServiceProxy);
    private readonly clinics = inject(ClinicActivationServiceProxy);
    private readonly tenants = inject(TenantServiceProxy);
    private readonly users = inject(UserServiceProxy);
    private readonly patients = inject(PatientServiceProxy);
    private readonly queue = inject(QueueServiceProxy);
    private readonly dashboard = inject(DashboardServiceProxy);
    private readonly platform = inject(PlatformDashboardServiceProxy);

    /** By page. The menu has already left out the pages that this user may not open. */
    private readonly counts: Record<string, () => Observable<number>> = {
        '/app/queue': () =>
            this.queue.get(undefined, undefined).pipe(
                map(({ date, sessions }) =>
                    (sessions ?? [])
                        // A session of yesterday that is still open is in the queue too
                        .filter((session) => session.date === date)
                        .reduce((sum, session) => sum + (session.patients?.length ?? 0), 0)
                )
            ),
        '/app/patients': () => this.patients.getAll(undefined, 1, 0).pipe(map(totalOf)),
        '/app/platform/reviews': () => this.reviews.getWaiting(1, 0).pipe(map(totalOf)),
        '/app/platform/clinics': () => this.clinics.getAll(undefined, undefined, 1, 0).pipe(map(totalOf)),
        '/app/tenants': () => this.tenants.getAll(undefined, undefined, undefined, 1, 0).pipe(map(totalOf)),
        '/app/users': () => this.users.getAll(undefined, undefined, undefined, undefined, 1, 0).pipe(map(totalOf)),
    };

    constructor(injector: Injector) {
        super(injector);
        const links = inject(AppMenu)
            .getLinks()
            .filter((link) => link.route !== '/app/home');
        this.cards = links
            .filter((link) => link.route in this.counts)
            .map((link) => ({ link, count: signal<Count>('loading') }));
        this.links = links.filter((link) => !(link.route in this.counts));
    }

    ngOnInit(): void {
        if (this.appSession.isApplicant) {
            this.router.navigate(['/app/application'], { replaceUrl: true });
            return;
        }
        this.cards.forEach((card) => this.load(card));
        this.loadFigures();
    }

    retry(): void {
        if (this.groups() === 'failed') {
            this.loadFigures();
        }
        this.cards.filter((card) => card.count() === 'failed').forEach((card) => this.load(card));
    }

    private loadFigures(): void {
        const isClinic = ['Clinic.Appointments.View', 'Clinic.Payments.View', 'Clinic.Reports'].some((permission) =>
            this.isGranted(permission)
        );
        const request = isClinic
            ? this.dashboard.getClinic().pipe(map((data) => this.showClinic(data)))
            : this.isGranted('Platform.Dashboard')
              ? this.platform.get().pipe(map((data) => this.showPlatform(data)))
              : null;
        if (!request) {
            return;
        }
        this.groups.set('loading');
        request.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
            next: (groups) => this.groups.set(groups),
            error: () => this.groups.set('failed'),
        });
    }

    private showClinic({ appointments, waitingReceipts, figures }: ClinicDashboardDto): FigureGroup[] {
        const day: Figure[] = [];
        const coming: Figure[] = [];
        const month: Figure[] = [];
        const page = '/app/appointments';
        if (appointments) {
            this.withoutDoctor.set(appointments.withoutDoctor);
            day.push(
                {
                    label: 'FigureToday',
                    value: appointments.today,
                    link: page,
                    query: { from: this.today, to: this.today },
                },
                { label: 'AppointmentStatus_Confirmed', value: appointments.confirmedToday },
                { label: 'FigureWaitingNow', value: appointments.waitingNow, link: '/app/queue' },
                { label: 'ReportCompleted', value: appointments.completedToday },
                { label: 'AppointmentStatus_NoShow', value: appointments.missedToday },
                { label: 'FigureCancelled', value: appointments.cancelledToday }
            );
            coming.push(
                {
                    label: 'FigurePending',
                    value: appointments.pending,
                    link: page,
                    query: { from: this.today, to: addDays(this.today, 92), status: 0 },
                },
                {
                    label: 'FigureNextDays',
                    value: appointments.nextDays,
                    link: page,
                    query: { from: addDays(this.today, 1), to: addDays(this.today, 7) },
                }
            );
        }
        if (typeof waitingReceipts === 'number') {
            coming.push({ label: 'FigureReceipts', value: waitingReceipts, link: '/app/payments' });
        }
        if (figures) {
            day.push({ label: 'FigureValue', value: this.pounds(figures.valueToday) });
            month.push(
                { label: 'FigureValue', value: this.pounds(figures.valueThisMonth), link: '/app/report' },
                { label: 'ReportCompletedFollowUps', value: figures.followUpsThisMonth },
                { label: 'FigureNewPatients', value: figures.newPatientsThisMonth }
            );
        }
        return [
            { title: 'FigureDay', figures: day },
            { title: 'FigureComing', figures: coming },
            { title: 'FigureThisMonth', figures: month },
        ].filter((group) => group.figures.length);
    }

    private showPlatform(data: PlatformDashboardDto): FigureGroup[] {
        this.plans.set(data.plans ?? []);
        return [
            {
                title: 'FigureWaiting',
                figures: [
                    { label: 'FigureLicense', value: data.waitingForLicense },
                    { label: 'FigureApproval', value: data.waitingForApproval },
                    { label: 'PaymentRequests', value: data.waitingPayments },
                    { label: 'FigureRefunds', value: data.refundsDue },
                ],
            },
            {
                title: 'Subscriptions',
                figures: [
                    { label: 'FigureActive', value: data.activeSubscriptions },
                    { label: 'FigureEnded', value: data.endedSubscriptions },
                    { label: 'FigureUnpaid', value: data.withoutSubscription },
                    { label: 'FigureMonthlyRevenue', value: this.pounds(data.monthlyRevenue) },
                    { label: 'FigurePaidThisMonth', value: this.pounds(data.paidThisMonth) },
                ],
            },
            {
                title: 'Tenants',
                figures: [
                    { label: 'FigureDoctors', value: data.doctors },
                    { label: 'FigureNewDoctors', value: data.newDoctorsThisMonth },
                    { label: 'FigureSuspended', value: data.suspendedDoctors },
                ],
            },
        ];
    }

    private pounds(amount: number): string {
        return this.l('PriceInPounds', amount.toLocaleString('en'));
    }

    private load({ link, count }: CountCard): void {
        count.set('loading');
        this.counts[link.route]()
            .pipe(takeUntilDestroyed(this.destroyRef))
            .subscribe({
                next: (total) => count.set(total),
                // The HTTP layer has already told the user
                error: () => count.set('failed'),
            });
    }
}

function totalOf(result: { totalCount?: number }): number {
    return result.totalCount ?? 0;
}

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
import { TableStatusComponent } from '@shared/components/loader/table-status.component';
import { today } from '@shared/helpers/dates';
import { MenuItem } from '@shared/layout/menu-item';
import { DayPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    ClinicActivationServiceProxy,
    DoctorReviewServiceProxy,
    PatientServiceProxy,
    QueueServiceProxy,
    TenantServiceProxy,
    UserServiceProxy,
} from '@shared/service-proxies/service-proxies';
import { AppMenu } from '../layout/app-menu';

type Count = number | 'loading' | 'failed';

interface CountCard {
    link: MenuItem;
    count: WritableSignal<Count>;
}

/**
 * The way to every page the user can open, with how much is in the main ones.
 * A doctor without a clinic yet goes on with their application.
 */
@Component({
    templateUrl: './home.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [DayPipe, DecimalPipe, LocalizePipe, RouterLink, TableStatusComponent],
})
export class HomeComponent extends AppComponentBase implements OnInit {
    readonly today = today();
    readonly cards: CountCard[];
    /** The pages without a count. */
    readonly links: MenuItem[];
    readonly loading = computed(() => this.cards.some((card) => card.count() === 'loading'));
    readonly failed = computed(() => this.cards.some((card) => card.count() === 'failed'));

    private readonly router = inject(Router);
    private readonly destroyRef = inject(DestroyRef);
    private readonly reviews = inject(DoctorReviewServiceProxy);
    private readonly clinics = inject(ClinicActivationServiceProxy);
    private readonly tenants = inject(TenantServiceProxy);
    private readonly users = inject(UserServiceProxy);
    private readonly patients = inject(PatientServiceProxy);
    private readonly queue = inject(QueueServiceProxy);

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
    }

    retry(): void {
        this.cards.filter((card) => card.count() === 'failed').forEach((card) => this.load(card));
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

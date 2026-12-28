import { ChangeDetectionStrategy, Component, computed, inject, Injector, OnInit, signal } from '@angular/core';
import { EMPTY, forkJoin, Observable, of } from 'rxjs';
import { switchMap } from 'rxjs/operators';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { PulseLoaderComponent } from '@shared/components/loader/pulse-loader.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { formatDay, formatTime, formatWeekday, today } from '@shared/helpers/dates';
import { loadAll } from '@shared/helpers/load-all';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    BranchDto,
    BranchServiceProxy,
    CreateEmergencyAbsenceDto,
    EmergencyAbsenceServiceProxy,
    ScheduleSessionServiceProxy,
    SessionDto,
} from '@shared/service-proxies/service-proxies';
import { SetupDialog } from '../setup/setup-dialog';
import { toApiTime, WEEK } from '../setup/week';

type Scope = 'All' | 'Branches' | 'Sessions';

/** The doctor cannot be there. Nothing is saved before the user has seen how many appointments lose their time. */
@Component({
    templateUrl: './absence-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe, PulseLoaderComponent],
})
export class AbsenceDialogComponent extends SetupDialog implements OnInit {
    /** Once it is saved. */
    savedId?: number;

    readonly today = today();
    readonly scopes: Scope[] = ['All', 'Branches', 'Sessions'];
    readonly branches = signal<BranchDto[] | null>(null);
    readonly sessions = signal<SessionDto[]>([]);
    readonly scope = signal<Scope>('All');
    readonly chosen = signal<ReadonlySet<number>>(new Set());
    readonly isChoiceMissing = computed(() => this.scope() !== 'All' && !this.chosen().size);
    readonly choices = computed(() =>
        this.scope() === 'Branches'
            ? this.branches().map(({ id, name }) => ({ id, name }))
            : this.sessions().map((session) => ({ id: session.id, name: this.sessionName(session) }))
    );

    reason = '';
    startsNow = true;
    fromDate = this.today;
    fromTime = '';
    toDate = this.today;
    toTime = '';

    private readonly service = inject(EmergencyAbsenceServiceProxy);
    private readonly branchService = inject(BranchServiceProxy);
    private readonly sessionService = inject(ScheduleSessionServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit(): void {
        forkJoin([
            this.branchService.getAll(100, 0),
            loadAll((max, skip) => this.sessionService.getAll(undefined, max, skip)),
        ]).subscribe({
            next: ([branches, sessions]) => {
                this.sessions.set(
                    sessions
                        .filter((session) => !session.validTo || session.validTo >= this.today)
                        .sort(
                            (a, b) =>
                                WEEK.indexOf(a.dayOfWeek) - WEEK.indexOf(b.dayOfWeek) ||
                                a.startTime.localeCompare(b.startTime)
                        )
                );
                this.branches.set(branches.items);
            },
            error: () => this.close(),
        });
    }

    setFrom(day: string): void {
        this.fromDate = day;
        if (this.toDate < day) {
            this.toDate = day;
        }
    }

    setScope(scope: Scope): void {
        this.scope.set(scope);
        this.chosen.set(new Set());
    }

    toggle(id: number): void {
        const ids = new Set(this.chosen());
        if (!ids.delete(id)) {
            ids.add(id);
        }
        this.chosen.set(ids);
    }

    save(): void {
        this.submit(this.create(0));
    }

    /** Asked again if another appointment was booked meanwhile. */
    private create(confirmedAppointmentCount: number): Observable<void> {
        const ids = [...this.chosen()];
        const input = new CreateEmergencyAbsenceDto({
            reason: this.reason,
            fromDate: this.startsNow ? undefined : this.fromDate,
            fromTime: this.startsNow || !this.fromTime ? undefined : toApiTime(this.fromTime),
            toDate: this.toDate,
            toTime: this.toTime ? toApiTime(this.toTime) : undefined,
            branchIds: this.scope() === 'Branches' ? ids : [],
            scheduleSessionIds: this.scope() === 'Sessions' ? ids : [],
            confirmedAppointmentCount,
        });
        return this.service.create(input).pipe(
            switchMap(({ id, appointmentCount, presentCount }) => {
                if (id) {
                    this.savedId = id;
                    return of(undefined);
                }
                return this.agree(appointmentCount, presentCount).pipe(
                    switchMap((isSure) => (isSure ? this.create(appointmentCount) : EMPTY))
                );
            })
        );
    }

    private agree(count: number, present: number): Observable<boolean> {
        const question = this.l('AbsenceQuestion', count);
        const text = present ? `${question} ${this.l('AbsencePresentCount', present)}` : question;
        return new Observable((answer) => {
            this.message.confirm(text, undefined, (isSure: boolean) => {
                answer.next(isSure);
                answer.complete();
            });
        });
    }

    private sessionName({ branchId, dayOfWeek, validFrom, validTo, startTime, endTime }: SessionDto): string {
        const day = validFrom === validTo ? formatDay(validFrom) : formatWeekday(dayOfWeek);
        const branch = this.branches().find(({ id }) => id === branchId)?.name ?? this.l('DeletedBranch');
        return `${day}, ${this.l('TimeRange', formatTime(startTime), formatTime(endTime))} - ${branch}`;
    }
}

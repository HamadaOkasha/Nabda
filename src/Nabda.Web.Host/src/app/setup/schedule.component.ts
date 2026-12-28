import { ChangeDetectionStrategy, Component, computed, inject, Injector, signal } from '@angular/core';
import { forkJoin, Observable } from 'rxjs';
import { map } from 'rxjs/operators';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { formatWeekday, today } from '@shared/helpers/dates';
import { loadAll } from '@shared/helpers/load-all';
import { LoadedPage } from '@shared/loaded-page';
import { ClockPipe, DayPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    BranchDto,
    BranchServiceProxy,
    ScheduleExceptionDto,
    ScheduleExceptionServiceProxy,
    ScheduleExceptionType,
    ScheduleMode,
    ScheduleSessionServiceProxy,
    ServiceDto,
    ServiceServiceProxy,
    SessionDto,
} from '@shared/service-proxies/service-proxies';
import { ExceptionDialogComponent } from './exception-dialog.component';
import { SessionDialogComponent } from './session-dialog.component';
import { SetupDialogs } from './setup-dialogs.service';
import { WEEK } from './week';

interface Data {
    sessions: SessionDto[];
    exceptions: ScheduleExceptionDto[];
    branches: BranchDto[];
    services: ServiceDto[];
}

/** The hours of each week, and the days that are different. */
@Component({
    templateUrl: './schedule.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [ClockPipe, DayPipe, LocalizePipe, PageStateComponent],
})
export class ScheduleComponent extends LoadedPage<Data> {
    readonly ScheduleMode = ScheduleMode;
    readonly ScheduleExceptionType = ScheduleExceptionType;
    readonly today = today();
    readonly branchId = signal<number | undefined>(undefined);
    readonly days = computed(() => {
        const branchId = this.branchId();
        const sessions = (this.data()?.sessions ?? [])
            .filter((session) => !branchId || session.branchId === branchId)
            .sort((a, b) => a.startTime.localeCompare(b.startTime));
        return WEEK.map((day) => ({
            name: formatWeekday(day),
            sessions: sessions.filter((session) => session.dayOfWeek === day),
        })).filter((day) => day.sessions.length);
    });

    private readonly sessions = inject(ScheduleSessionServiceProxy);
    private readonly exceptions = inject(ScheduleExceptionServiceProxy);
    private readonly branches = inject(BranchServiceProxy);
    private readonly services = inject(ServiceServiceProxy);
    private readonly dialogs = inject(SetupDialogs);

    constructor(injector: Injector) {
        super(injector);
    }

    branchName(id: number | undefined): string {
        return id
            ? (this.data().branches.find((branch) => branch.id === id)?.name ?? this.l('DeletedBranch'))
            : this.l('AllBranches');
    }

    editSession(session?: SessionDto): void {
        const { branches, services } = this.data();
        this.dialogs.open(SessionDialogComponent, { session, branches, services, branchId: this.branchId() }, () =>
            this.reload()
        );
    }

    removeSession(session: SessionDto): void {
        this.ask('DeleteSessionQuestion', formatWeekday(session.dayOfWeek), () =>
            this.run(this.sessions.delete(session.id), 'SuccessfullyDeleted')
        );
    }

    addException(): void {
        this.dialogs.open(ExceptionDialogComponent, { branches: this.data().branches }, () => this.reload());
    }

    removeException(exception: ScheduleExceptionDto): void {
        this.ask('DeleteExceptionQuestion', '', () =>
            this.run(this.exceptions.delete(exception.id), 'SuccessfullyDeleted')
        );
    }

    protected load(): Observable<Data> {
        return forkJoin([
            loadAll((max, skip) => this.sessions.getAll(undefined, max, skip)),
            loadAll((max, skip) => this.exceptions.getAll(this.today, max, skip)),
            this.branches.getAll(100, 0),
            this.services.getAll(100, 0),
        ]).pipe(
            map(([sessions, exceptions, branches, services]) => ({
                // The hours of the past are kept for the appointments they had
                sessions: sessions.filter((session) => !session.validTo || session.validTo >= this.today),
                exceptions,
                branches: branches.items,
                services: services.items,
            }))
        );
    }
}

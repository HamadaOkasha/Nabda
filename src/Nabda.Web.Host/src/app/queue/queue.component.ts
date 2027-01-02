import {
    ChangeDetectionStrategy,
    Component,
    computed,
    DestroyRef,
    inject,
    Injector,
    OnInit,
    signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NgTemplateOutlet } from '@angular/common';
import { BsModalService } from 'ngx-bootstrap/modal';
import { EMPTY, exhaustMap, filter, fromEvent, interval, merge, Observable, Subject } from 'rxjs';
import { catchError, finalize } from 'rxjs/operators';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { AppComponentBase } from '@shared/app-component-base';
import { CallSoundComponent } from '@shared/components/call-sound/call-sound.component';
import { PulseLoaderComponent } from '@shared/components/loader/pulse-loader.component';
import { formatDay } from '@shared/helpers/dates';
import { PatientCaller } from '@shared/helpers/patient-caller';
import { ClockPipe, DayPipe, InstantPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    AppointmentServiceProxy,
    AppointmentStatus,
    AppointmentType,
    BranchDto,
    BranchServiceProxy,
    DailyQueueDto,
    Int64EntityDto,
    QueueItemDto,
    QueueServiceProxy,
    QueueSessionDto,
    QueueSessionInput,
    QueueStatus,
} from '@shared/service-proxies/service-proxies';
import { STATUS_BADGES } from '../appointments/appointment-status';
import { AppointmentDialogs } from '../appointments/appointment-dialogs.service';
import { VisitDialogComponent } from '../medical/visit-dialog.component';
import { SetupDialogs } from '../setup/setup-dialogs.service';
import { UrgentDialogComponent } from './urgent-dialog.component';

const REFRESH_EVERY = 15000;
/** A call that is found later than this is not news any more. Browsers ask only once a minute in a hidden tab. */
const OLD_ANSWER = 150000;
const BRANCH_KEY = 'nabda.queueBranch';

interface SessionView {
    session: QueueSessionDto;
    /** Called, or with the doctor. */
    now: QueueItemDto[];
    waiting: QueueItemDto[];
    skipped: QueueItemDto[];
    expected: QueueItemDto[];
    done: QueueItemDto[];
}

/** The day at the reception: who is expected, who is waiting, and who is with the doctor. */
@Component({
    templateUrl: './queue.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [
        CallSoundComponent,
        ClockPipe,
        DayPipe,
        InstantPipe,
        LocalizePipe,
        NgTemplateOutlet,
        PulseLoaderComponent,
    ],
})
export class QueueComponent extends AppComponentBase implements OnInit {
    readonly queue = signal<DailyQueueDto | null>(null);
    readonly branches = signal<BranchDto[]>([]);
    readonly branchId = signal<number | undefined>(undefined);
    /** The last answer is old: say so instead of showing it as if it were true. */
    readonly failed = signal(false);
    readonly busy = signal(false);
    readonly sessions = computed(() => (this.queue()?.sessions ?? []).map((session) => this.group(session)));
    /** The patient with the doctor belongs to a session that is not on this page. */
    readonly isOpenElsewhere = computed(() => {
        const open = this.queue()?.openConsultation;
        return !!open && !this.sessions().some((s) => s.now.some((item) => item.entryId === open.id));
    });

    readonly badges = STATUS_BADGES;
    readonly QueueStatus = QueueStatus;
    readonly AppointmentStatus = AppointmentStatus;
    readonly AppointmentType = AppointmentType;
    readonly canCreate = this.isGranted('Clinic.Appointments.Create');
    readonly canConfirm = this.isGranted('Clinic.Appointments.Confirm');
    readonly canView = this.isGranted('Clinic.Appointments.View');
    readonly canWriteVisits = this.isGranted('Clinic.Medical.Edit') && this.feature.isEnabled('Nabda.MedicalRecords');

    private readonly reload = new Subject<void>();
    private readonly service = inject(QueueServiceProxy);
    private readonly appointments = inject(AppointmentServiceProxy);
    private readonly branchService = inject(BranchServiceProxy);
    private readonly dialogs = inject(AppointmentDialogs);
    private readonly setupDialogs = inject(SetupDialogs);
    private readonly modals = inject(BsModalService);
    private readonly caller = inject(PatientCaller);
    private readonly destroyRef = inject(DestroyRef);
    private changes = 0;
    private answeredAt = 0;
    /** Called from this page: to be heard, however old the answer before is. */
    private ownCall: number | undefined;

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit(): void {
        this.branchId.set(Number(this.readBranch()) || undefined);
        merge(
            this.reload,
            // Other devices change the queue too
            merge(interval(REFRESH_EVERY), fromEvent(document, 'visibilitychange')).pipe(
                // Calls are heard from a hidden tab too
                filter(() => (!document.hidden || this.caller.isOn()) && !this.busy())
            )
        )
            .pipe(
                exhaustMap(() => this.load()),
                takeUntilDestroyed(this.destroyRef)
            )
            .subscribe();

        this.reload.next();
        this.branchService
            .getAll(100, 0)
            .pipe(takeUntilDestroyed(this.destroyRef))
            .subscribe({
                next: (result) => {
                    this.branches.set(result.items);
                    // A remembered branch may be gone
                    if (this.branchId() && !result.items.some((branch) => branch.id === this.branchId())) {
                        this.setBranch(undefined);
                    }
                },
                // Without the list there is no way to choose another branch
                error: () => this.setBranch(undefined),
            });
    }

    refresh(): void {
        this.changes++;
        this.reload.next();
    }

    setBranch(id: number | undefined): void {
        this.branchId.set(id);
        try {
            localStorage.setItem(BRANCH_KEY, id ? String(id) : '');
        } catch {
            // Storage is blocked: the choice lasts for this page
        }
        this.queue.set(null);
        this.refresh();
    }

    checkIn(item: QueueItemDto): void {
        this.run(this.service.checkIn(new Int64EntityDto({ id: item.appointmentId })));
    }

    confirm(item: QueueItemDto): void {
        this.run(this.appointments.confirm(new Int64EntityDto({ id: item.appointmentId })));
    }

    callNext(session: QueueSessionDto): void {
        this.run(this.service.callNext(this.inputOf(session)), (result) => {
            this.ownCall = result.entryId;
            if (!result.entryId) {
                this.notify.info(this.l('NobodyWaiting'));
            }
        });
    }

    /** Only the sound: the patient has been called already. */
    callAgain(item: QueueItemDto): void {
        this.caller.call(item.queueNumber);
    }

    start(item: QueueItemDto): void {
        this.run(this.service.start(this.entryOf(item)));
    }

    finish(item: QueueItemDto): void {
        this.run(this.service.finish(this.entryOf(item)));
    }

    skip(item: QueueItemDto): void {
        this.run(this.service.skip(this.entryOf(item)));
    }

    returnToWaiting(item: QueueItemDto): void {
        this.run(this.service.returnToWaiting(this.entryOf(item)));
    }

    leave(item: QueueItemDto): void {
        this.ask('LeaveQuestion', item.patientName, () => this.run(this.service.leave(this.entryOf(item))));
    }

    markUrgent(item: QueueItemDto): void {
        const dialog = this.modals.show(UrgentDialogComponent, {
            ignoreBackdropClick: true,
            initialState: { entryId: item.entryId, patientName: item.patientName },
        });
        dialog.content.onSave.subscribe(() => this.refresh());
    }

    unmarkUrgent(item: QueueItemDto): void {
        this.run(this.service.unmarkUrgent(this.entryOf(item)));
    }

    closeSession(session: QueueSessionDto): void {
        this.ask('CloseSessionQuestion', formatDay(session.date), () =>
            this.run(this.service.closeSession(this.inputOf(session)), (result) =>
                this.notify.success(this.l('SessionClosed', result.missed, result.left, result.unanswered))
            )
        );
    }

    addWalkIn(session: QueueSessionDto): void {
        this.dialogs.create(session, () => this.refresh());
    }

    addAppointment(): void {
        this.dialogs.create(null, () => this.refresh());
    }

    showDetails(item: QueueItemDto): void {
        this.dialogs.details(item.appointmentId, () => this.refresh());
    }

    writeVisit(item: QueueItemDto): void {
        this.setupDialogs.open(VisitDialogComponent, { appointmentId: item.appointmentId }, () => this.refresh());
    }

    private group(session: QueueSessionDto): SessionView {
        const withStatus = (...statuses: QueueStatus[]) =>
            session.patients.filter((item) => item.status != null && statuses.includes(item.status));

        return {
            session,
            now: withStatus(QueueStatus.Called, QueueStatus.InConsultation),
            waiting: withStatus(QueueStatus.Waiting),
            skipped: withStatus(QueueStatus.Skipped),
            expected: session.patients.filter(
                (item) => item.status == null && item.appointmentStatus !== AppointmentStatus.NoShow
            ),
            done: session.patients.filter(
                (item) =>
                    item.status === QueueStatus.Completed ||
                    item.status === QueueStatus.Left ||
                    (item.status == null && item.appointmentStatus === AppointmentStatus.NoShow)
            ),
        };
    }

    private load(): Observable<unknown> {
        const started = this.changes;
        return new Observable<void>((observer) =>
            this.service
                .get(undefined, this.branchId())
                .pipe(
                    catchError(() => {
                        this.failed.set(true);
                        return EMPTY;
                    }),
                    finalize(() => {
                        observer.complete();
                        // Something changed while this answer was on its way
                        if (started !== this.changes) {
                            this.reload.next();
                        }
                    })
                )
                .subscribe((queue) => {
                    if (started === this.changes) {
                        this.failed.set(false);
                        this.announce(this.queue(), queue);
                        this.queue.set(queue);
                    }
                })
        );
    }

    /** Also calls from other devices: the doctor calls, and the computer at the reception is heard. */
    private announce(before: DailyQueueDto | null, after: DailyQueueDto): void {
        const isRecent = !!before && Date.now() - this.answeredAt < OLD_ANSWER;
        const known = new Set(callsOf(before).map(keyOf));
        for (const item of callsOf(after)) {
            if (!known.has(keyOf(item)) && (isRecent || item.entryId === this.ownCall)) {
                this.caller.call(item.queueNumber);
            }
        }
        this.ownCall = undefined;
        this.answeredAt = Date.now();
    }

    /** One change at a time, then the queue as it is now: also after a refusal, which means that it had changed. */
    private run<T>(request: Observable<T>, done?: (result: T) => void): void {
        if (this.busy()) {
            return;
        }

        this.busy.set(true);
        request
            .pipe(
                finalize(() => {
                    this.busy.set(false);
                    this.refresh();
                })
            )
            .subscribe({ next: done, error: () => {} });
    }

    private ask(question: string, argument: string, yes: () => void): void {
        this.message.confirm(this.l(question, argument), undefined, (isSure: boolean) => {
            if (isSure) {
                yes();
            }
        });
    }

    private entryOf(item: QueueItemDto): Int64EntityDto {
        return new Int64EntityDto({ id: item.entryId });
    }

    private inputOf(session: QueueSessionDto): QueueSessionInput {
        return new QueueSessionInput({ scheduleSessionId: session.scheduleSessionId, date: session.date });
    }

    private readBranch(): string | null {
        try {
            return localStorage.getItem(BRANCH_KEY);
        } catch {
            return null;
        }
    }
}

function callsOf(queue: DailyQueueDto | null): QueueItemDto[] {
    return (queue?.sessions ?? []).flatMap((s) => s.patients.filter((item) => item.status === QueueStatus.Called));
}

/** Somebody who is called a second time is a new call. */
function keyOf(item: QueueItemDto): string {
    return `${item.entryId} ${item.calledTime?.valueOf()}`;
}

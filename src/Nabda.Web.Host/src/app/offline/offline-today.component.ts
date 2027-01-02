import { ChangeDetectionStrategy, Component, computed, inject, Injector } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { BsModalService } from 'ngx-bootstrap/modal';
import { AppComponentBase } from '@shared/app-component-base';
import { CallSoundComponent } from '@shared/components/call-sound/call-sound.component';
import { formatInstant, today } from '@shared/helpers/dates';
import { PatientCaller } from '@shared/helpers/patient-caller';
import { OfflineSession as OfflineSessionService } from '@shared/offline/offline-session';
import { OfflineRecord, OfflineSession, OfflineVisit } from '@shared/offline/offline-types';
import { OfflineItem, ofItem, orderQueue } from '@shared/offline/offline-view';
import { OfflineWork } from '@shared/offline/offline-work';
import { ClockPipe, DayPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    AppointmentStatus,
    AppointmentType,
    OfflineOperationType,
    QueueStatus,
} from '@shared/service-proxies/service-proxies';
import { STATUS_BADGES } from '../appointments/appointment-status';
import { OfflineBookDialogComponent } from './offline-book-dialog.component';
import { OfflineCashDialogComponent } from './offline-cash-dialog.component';
import { OfflineRecordDialogComponent } from './offline-record-dialog.component';
import { OfflineUrgentDialogComponent } from './offline-urgent-dialog.component';
import { OfflineVisitDialogComponent } from './offline-visit-dialog.component';

/** How long a night session is worked on after its end, as on the server. */
const AFTER_SESSION = 3 * 3600_000;

interface SessionView {
    session: OfflineSession;
    /** Called, or with the doctor. */
    now: OfflineItem[];
    waiting: OfflineItem[];
    /** Whoever is called next. After two others that is somebody who did not answer before. */
    next?: OfflineItem;
    skipped: OfflineItem[];
    expected: OfflineItem[];
    done: OfflineItem[];
}

/** The day at the clinic without internet: as the queue page, from what this browser has. */
@Component({
    selector: 'app-offline-today',
    templateUrl: './offline-today.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [CallSoundComponent, ClockPipe, DayPipe, LocalizePipe, NgTemplateOutlet],
})
export class OfflineTodayComponent extends AppComponentBase {
    readonly work = inject(OfflineWork);
    readonly sessions = computed<SessionView[]>(() => {
        const view = this.work.view();
        const now = this.session.now();
        const late = this.session.content()?.lateAfterMinutes ?? 0;
        return (view?.sessions ?? [])
            .filter((session) => isToday(session, now))
            .map((session) => this.group(session, view.items, late, now));
    });
    /** Only one patient is with the doctor, in all sessions. */
    readonly isDoctorBusy = computed(() =>
        (this.work.view()?.items ?? []).some((item) => item.status === QueueStatus.InConsultation)
    );
    readonly canQueue = computed(() => this.has('Clinic.Queue'));
    readonly isDoctor = computed(() => this.has('Clinic.Medical.Edit'));
    readonly canTakeMoney = computed(() => this.has('Clinic.Payments.Verify'));
    readonly canBook = computed(() => !!this.session.content()?.services);
    /** Only the doctor has them, and only on the day they are for. */
    readonly hasRecords = computed(() => this.isDoctor() && !!this.session.records());

    readonly badges = STATUS_BADGES;
    readonly QueueStatus = QueueStatus;
    readonly AppointmentStatus = AppointmentStatus;
    readonly AppointmentType = AppointmentType;

    private readonly session = inject(OfflineSessionService);
    private readonly caller = inject(PatientCaller);
    private readonly modals = inject(BsModalService);

    constructor(injector: Injector) {
        super(injector);
    }

    checkIn(item: OfflineItem): void {
        this.run(this.work.checkIn(item));
    }

    callNext({ next }: SessionView): void {
        this.run(this.work.add(next, { type: OfflineOperationType.Call }).then(() => this.callAgain(next)));
    }

    /** Only the sound: the patient has been called already. */
    callAgain(item: OfflineItem): void {
        this.caller.call(item.queueNumber);
    }

    start(item: OfflineItem): void {
        const { scheduleSessionId, sessionDate } = item;
        this.run(this.work.add(item, { type: OfflineOperationType.Start, scheduleSessionId, sessionDate }));
    }

    finish(item: OfflineItem): void {
        this.do(item, OfflineOperationType.Finish);
    }

    skip(item: OfflineItem): void {
        this.do(item, OfflineOperationType.Skip);
    }

    returnToWaiting(item: OfflineItem): void {
        this.do(item, OfflineOperationType.ReturnToWaiting);
    }

    leave(item: OfflineItem): void {
        this.message.confirm(this.l('LeaveQuestion', item.patientName), undefined, (isSure: boolean) => {
            if (isSure) {
                this.do(item, OfflineOperationType.Leave);
            }
        });
    }

    markUrgent(item: OfflineItem): void {
        this.modals.show(OfflineUrgentDialogComponent, { ...DIALOG, initialState: { item } });
    }

    unmarkUrgent(item: OfflineItem): void {
        this.do(item, OfflineOperationType.SetUrgent);
    }

    takeMoney(item: OfflineItem): void {
        this.modals.show(OfflineCashDialogComponent, { ...DIALOG, initialState: { item } });
    }

    addWalkIn(session: OfflineSession): void {
        const { scheduleSessionId, date, branchId, branchName } = session;
        this.modals.show(OfflineBookDialogComponent, {
            ...DIALOG,
            class: 'modal-lg',
            initialState: { walkIn: { scheduleSessionId, date, branchId, branchName } },
        });
    }

    writeVisit(item: OfflineItem): void {
        const record = this.recordOf(item);
        this.modals.show(OfflineVisitDialogComponent, {
            ...DIALOG,
            class: 'modal-lg',
            initialState: { item, record, visit: this.visitOf(item, record) },
        });
        this.noteViewed(item);
    }

    showRecord(item: OfflineItem): void {
        this.modals.show(OfflineRecordDialogComponent, {
            class: 'modal-lg',
            initialState: { patientName: item.patientName, record: this.recordOf(item) },
        });
        this.noteViewed(item);
    }

    recordOf(item: OfflineItem): OfflineRecord | undefined {
        return this.work
            .view()
            ?.records.find((r) =>
                item.patientId ? r.patientId === item.patientId : r.visits.some((visit) => ofItem(visit, item))
            );
    }

    /** On the clock in Egypt. */
    timeOf(time: string): string {
        return formatInstant({ toDate: () => new Date(time) }, false);
    }

    remaining(item: OfflineItem): number | null {
        return item.price == null ? null : item.price - (item.paid ?? 0);
    }

    private visitOf(item: OfflineItem, record?: OfflineRecord): OfflineVisit | undefined {
        return record?.visits.find((visit) => ofItem(visit, item));
    }

    /** The clinic keeps a list of who has read which record. For a patient who was booked here there is none yet. */
    private noteViewed(item: OfflineItem): void {
        if (item.patientId && this.recordOf(item)) {
            this.do(item, OfflineOperationType.RecordViewed);
        }
    }

    private has(permission: string): boolean {
        return !!this.session.content() && this.work.can(permission);
    }

    private do(item: OfflineItem, type: OfflineOperationType): void {
        this.run(this.work.add(item, { type }));
    }

    private run(saving: Promise<unknown>): void {
        saving.catch((error) => {
            console.error(error);
            this.message.error(this.l('OfflineSaveFailed'));
        });
    }

    private group(session: OfflineSession, all: OfflineItem[], late: number, now: number): SessionView {
        const items = all.filter(
            (item) => item.scheduleSessionId === session.scheduleSessionId && item.sessionDate === session.date
        );
        const queue = orderQueue(items, late, now);
        const isMissing = (item: OfflineItem) => item.status == null;
        return {
            session,
            now: items.filter((i) => i.status === QueueStatus.Called || i.status === QueueStatus.InConsultation),
            waiting: queue.filter((i) => i.status === QueueStatus.Waiting),
            next: queue[0],
            skipped: queue.filter((i) => i.status === QueueStatus.Skipped),
            expected: items
                .filter((i) => isMissing(i) && i.appointmentStatus <= AppointmentStatus.Confirmed)
                .sort((a, b) => (a.startUtc ?? '').localeCompare(b.startUtc ?? '')),
            done: items.filter(
                (i) =>
                    i.status === QueueStatus.Completed ||
                    i.status === QueueStatus.Left ||
                    (isMissing(i) && i.appointmentStatus > AppointmentStatus.Confirmed)
            ),
        };
    }
}

const DIALOG = { ignoreBackdropClick: true, keyboard: false };

/** Also after midnight, if it runs that late. */
export function isToday(session: OfflineSession, now: number): boolean {
    const end = Date.parse(session.endUtc);
    const day = today(new Date(now));
    return session.date === day || (session.date < day && now < end + AFTER_SESSION && today(new Date(end)) === day);
}

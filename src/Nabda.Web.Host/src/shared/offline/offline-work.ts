import { computed, inject, Injectable, signal } from '@angular/core';
import { DeviceStatus, OfflineOperationType, SyncReason, SyncResult } from '@shared/service-proxies/service-proxies';
import { OfflineApi, OfflineApiError } from './offline-api';
import { seal } from './offline-crypto';
import { changeUser, getMeta, getRow, transact } from './offline-db';
import { OfflineDevice } from './offline-device';
import { OfflineSession } from './offline-session';
import { isUnsent, OfflineOperation, OpenOperation, OperationState } from './offline-types';
import { buildView, OfflineItem, OfflineView } from './offline-view';

const WRITE_LOCK = 'nabda-offline-write';
const MAX_OPERATIONS = 25;
const MAX_LENGTH = 400_000;
const TICK = 15_000;
const EVERY = 4;
const DOWNLOAD_AFTER = 5 * 60_000;

/** Why nothing is sent although there is something to send. */
export type SyncProblem = 'signIn' | 'otherUser' | 'otherClinic' | 'refused' | null;

interface OperationResult {
    id: string;
    result?: SyncResult;
    reason: SyncReason;
    appointmentId?: number;
}

type NewOperation = Omit<OfflineOperation, 'id' | 'sequence' | 'executedAt'>;

/** What is done without internet: kept until the server has it, and shown as if it had. */
@Injectable({ providedIn: 'root' })
export class OfflineWork {
    readonly view = computed<OfflineView | null>(() => {
        const content = this.session.content();
        if (!this.session.canWork() || !content) {
            return null;
        }
        // Those that were refused are not true
        const counted = this.session
            .operations()
            .filter(({ record }) => record.state !== 'refused' && (record.state !== 'done' || record.isApplied));
        return buildView(
            content,
            this.session.records() ?? [],
            counted.map((o) => o.operation),
            this.session.user().booked
        );
    });
    readonly unsent = computed(() => this.session.operations().filter((o) => isUnsent(o.record.state)));
    readonly isOnline = signal(false);
    readonly isSending = signal(false);
    readonly problem = signal<SyncProblem>(null);

    private readonly session = inject(OfflineSession);
    private readonly device = inject(OfflineDevice);
    private readonly api = inject(OfflineApi);
    private running: Promise<void> | null = null;
    private isStarted = false;
    private wantsNewData = false;

    get isDoctor(): boolean {
        return this.can('Clinic.Medical.Edit');
    }

    start(): void {
        if (this.isStarted) {
            return;
        }
        this.isStarted = true;
        window.addEventListener('online', () => void this.refresh());
        window.addEventListener('offline', () => this.isOnline.set(false));
        // They may have signed in in another tab
        document.addEventListener('visibilitychange', () => {
            if (!document.hidden && this.problem()) {
                void this.refresh();
            }
        });
        let ticks = 0;
        setInterval(() => {
            // Work that waits goes as soon as it can
            if (++ticks % EVERY === 0 || this.unsent().length) {
                void this.refresh();
            }
        }, TICK);
    }

    can(permission: string): boolean {
        return !!this.session.content()?.permissions.includes(permission);
    }

    /** Saves one thing that was done. It is on the disk when this is done. */
    async add(item: OfflineItem | null, operation: NewOperation): Promise<string> {
        return this.save(item?.patientName ?? operation.booking.fullName, {
            ...operation,
            appointmentId: item?.appointmentId ?? undefined,
            bookingOperationId: item && !item.appointmentId ? item.bookingOperationId : undefined,
        });
    }

    async checkIn(item: OfflineItem): Promise<void> {
        const { scheduleSessionId, sessionDate } = item;
        await this.add(item, { type: OfflineOperationType.CheckIn, scheduleSessionId, sessionDate });
    }

    /** Changes a note that has not left this browser, or adds one on top of it. */
    async saveVisit(item: OfflineItem, visit: OfflineOperation['visit']): Promise<void> {
        const last = this.unsent()
            .filter(
                ({ operation: o }) =>
                    o.type === OfflineOperationType.SaveVisit &&
                    (item.appointmentId ? o.appointmentId === item.appointmentId : o.bookingOperationId === item.key)
            )
            .pop();
        const replaced = last?.record.state === 'pending' ? last : null;
        await this.save(
            item.patientName,
            {
                type: OfflineOperationType.SaveVisit,
                appointmentId: item.appointmentId ?? undefined,
                bookingOperationId: item.appointmentId ? undefined : item.bookingOperationId,
                visit: {
                    ...visit,
                    versionNumber: replaced ? replaced.operation.visit.versionNumber : visit.versionNumber,
                },
            },
            replaced?.record.id
        );
    }

    /** What the server did not take and nobody else knows of. */
    async discard(id: string): Promise<void> {
        await transact(['operations'], (tx) => tx.objectStore('operations').delete(id));
        this.device.tell('changed');
        await this.session.reload();
    }

    /**
     * Sends what is there and gets new data. Runs once at a time.
     * @param isForOpening The user has just unlocked, and sees what the clinic did in the meantime.
     */
    async refresh(isForOpening = false): Promise<void> {
        if (isForOpening) {
            this.wantsNewData = true;
            await this.running; // It began before the data were open
        }
        this.running ??= this.run().finally(() => (this.running = null));
        return this.running;
    }

    private async run(): Promise<void> {
        if (!this.device.record()) {
            return;
        }
        if (!navigator.onLine) {
            this.isOnline.set(false);
            return;
        }
        const userId = this.session.user()?.userId;
        try {
            const signedIn = await this.api.signIn();
            this.isOnline.set(true);
            if (!signedIn) {
                this.problem.set('signIn');
                // It may have been revoked, and then nobody has to sign in first for that
                await this.device.check().catch(() => {});
                await this.session.reload();
                return;
            }
            await this.device.contact(signedIn);
            if (!userId && this.device.record().status === DeviceStatus.Revoked) {
                await this.device.check();
                await this.session.reload();
                return;
            }
            if (!userId || signedIn !== userId) {
                this.problem.set(userId ? 'otherUser' : null);
                return;
            }
            this.problem.set(null);
            const didSend = await this.send(userId);
            if (didSend) {
                await this.device.contact(userId); // Nobody has to wait for that any more
            }
            if (this.device.record().status === DeviceStatus.Revoked) {
                await this.leave();
                return;
            }
            const issuedAt = Date.parse(this.session.content()?.issuedAt ?? '') || 0;
            if (
                this.device.isApproved() &&
                (didSend || this.wantsNewData || this.device.now() - issuedAt > DOWNLOAD_AFTER)
            ) {
                await this.device.download(userId);
                this.wantsNewData = false;
                await this.session.reload();
            }
        } catch (error) {
            this.explain(error);
        }
    }

    /** @returns Whether the server has something that it did not have before. */
    private async send(userId: number): Promise<boolean> {
        await this.session.reload();
        let didSend = this.session.operations().some((o) => o.record.state === 'done');
        // Somebody else may have unlocked meanwhile, and their work must not go under this name
        while (this.unsent().length && this.session.user()?.userId === userId) {
            const batch = this.nextBatch();
            this.isSending.set(true);
            try {
                const isAllTaken = await this.device.alone(() => this.sendBatch(userId, batch));
                didSend = true;
                await this.session.reload();
                if (!isAllTaken || !this.session.isOpen()) {
                    break;
                }
            } finally {
                this.isSending.set(false);
            }
        }
        return didSend;
    }

    private nextBatch(): OpenOperation[] {
        const batch: OpenOperation[] = [];
        let length = 0;
        for (const operation of this.unsent().slice(0, MAX_OPERATIONS)) {
            length += operation.json.length;
            if (batch.length && length > MAX_LENGTH) {
                break;
            }
            batch.push(operation);
        }
        return batch;
    }

    private async sendBatch(userId: number, batch: OpenOperation[]): Promise<boolean> {
        // From now on the server may have them, so they must not change any more
        const present: OpenOperation[] = [];
        const own = batch.filter((operation) => operation.record.userId === userId);
        await navigator.locks.request(WRITE_LOCK, () =>
            transact(['operations'], (tx) => {
                const store = tx.objectStore('operations');
                for (const operation of own) {
                    const request = store.get(operation.record.id);
                    request.onsuccess = () => {
                        // Another tab may have sent it, or replaced it with a newer text
                        if (request.result && isUnsent(request.result.state)) {
                            present.push(operation);
                            store.put({ ...request.result, state: 'sent' satisfies OperationState });
                        }
                    };
                }
            })
        );
        if (!present.length) {
            return true;
        }
        const { results } = await this.api.post<{ results: OperationResult[] }>('OfflineSync/PushOperations', {
            ...(await this.device.prove(userId)),
            operations: present.map((o) => o.json),
        });
        const taken = results.map((result, index) => ({ result, sent: present[index] })).filter((r) => r.result.result);
        await transact(['operations', 'users'], (tx) => {
            const store = tx.objectStore('operations');
            for (const { result, sent } of taken) {
                // Something is wrong with the text itself, and it may be that only this browser has it
                const isLost = result.reason === SyncReason.Invalid;
                const state: OperationState = isLost ? 'refused' : 'done';
                store.put({ ...sent.record, state, isApplied: result.result === SyncResult.Applied });
            }
            changeUser(tx, userId, (user) => {
                user.refused += taken.filter((r) => r.result.result !== SyncResult.Applied).length;
                for (const { result, sent } of taken) {
                    if (sent.operation.type === OfflineOperationType.Book && result.appointmentId) {
                        user.booked[sent.operation.id] = result.appointmentId;
                    }
                }
            });
        });
        this.device.tell('changed');
        return taken.length === present.length;
    }

    /** The device was revoked. Its last work has just been sent, for someone to decide about. */
    private async leave(): Promise<void> {
        if (this.unsent().length) {
            return;
        }
        await this.session.lock();
        await new Promise((resolve) => setTimeout(resolve, 500)); // Until all tabs have let go of the data
        await this.device.check();
        await this.session.reload();
    }

    private explain(error: unknown): void {
        if (!(error instanceof OfflineApiError)) {
            throw error;
        }
        this.isOnline.set(error.kind !== 'unreachable');
        if (error.kind === 'signedOut') {
            this.problem.set('signIn');
        } else if (error.kind === 'refused') {
            this.problem.set(this.device.isOfAnother() ? 'otherClinic' : 'refused');
        }
    }

    /** @returns The ID of the operation. */
    private async save(patientName: string, operation: NewOperation, replacedId?: string): Promise<string> {
        const id = crypto.randomUUID();
        const [user, key] = [this.session.user(), this.session.dataKey];
        // A note that was begun in time is kept in any case. The server decides whether it came too late
        const isNote = operation.type === OfflineOperationType.SaveVisit;
        if (!user || !key || !(isNote || this.session.canWork())) {
            throw new Error('The offline data are locked.');
        }
        await navigator.locks.request(WRITE_LOCK, async () => {
            const sequence = ((await getMeta('sequence')) ?? 0) + 1;
            const counters = (await getMeta('counters')) ?? {};
            let queueNumber: number | undefined;
            if (operation.type === OfflineOperationType.CheckIn) {
                // Across all users of this browser, whose data are closed to each other
                const session = `${operation.sessionDate}|${operation.scheduleSessionId}`;
                counters[session] = (counters[session] ?? 0) + 1;
                queueNumber = this.device.record().code * 1000 + counters[session];
                for (const old of Object.keys(counters).filter((k) => k < daysAgo(3))) {
                    delete counters[old];
                }
            }
            // It may have been sent while the doctor was still writing. Then the new text comes on top of it
            const replaced = replacedId && (await getRow('operations', replacedId));
            const isReplacing = replaced && replaced.state === 'pending';
            if (replacedId && !isReplacing) {
                operation.visit.versionNumber++;
            }
            const executedAt = new Date(this.device.now()).toISOString();
            const json = JSON.stringify({ ...operation, queueNumber, id, sequence, executedAt });
            const sealed = await seal(key, { json, patientName }, `operation|${id}`);
            await transact(['operations', 'meta'], (tx) => {
                tx.objectStore('meta').put(sequence, 'sequence');
                tx.objectStore('meta').put(counters, 'counters');
                if (isReplacing) {
                    tx.objectStore('operations').delete(replacedId);
                }
                tx.objectStore('operations').put({ id, userId: user.userId, sequence, state: 'pending', sealed });
            });
        });
        this.device.tell('changed');
        await this.session.reload();
        if (this.isOnline()) {
            void this.refresh();
        }
        return id;
    }
}

/** Such as "2026-12-31", which sorts like the day. */
function daysAgo(count: number): string {
    return new Date(Date.now() - count * 86400_000).toISOString().slice(0, 10);
}

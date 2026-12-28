import { computed, inject, Injectable, signal } from '@angular/core';
import { importKey, openPrivateKey, unseal, unsealEnvelope, unwrapWithPin } from './offline-crypto';
import { getRow, getRows, transact, updateUser } from './offline-db';
import { OfflineDevice, OPEN_LOCK } from './offline-device';
import {
    OfflinePackage,
    OfflineRecord,
    OfflineUserRecord,
    OpenOperation,
    OperationContent,
    OperationRecord,
} from './offline-types';

const PIN_LOCK = 'nabda-offline-pin';
const MAX_WRONG_PINS = 5;
const IDLE_LIMIT = 10 * 60_000;
const LIFETIME = 24 * 3600_000;
const TICK = 10_000;

export type UnlockResult = 'open' | 'wrong' | 'lost';

/**
 * The data of one user, open in this tab. They are locked with a PIN, and the key is only in memory: after ten minutes
 * without use, or a reload, the PIN is asked for again.
 */
@Injectable({ providedIn: 'root' })
export class OfflineSession {
    /** Those who have a PIN here, for the choice on the locked page. */
    readonly users = signal<OfflineUserRecord[]>([]);
    /** How much each of them still has to send. */
    readonly waiting = signal<Record<number, number>>({});
    readonly user = signal<OfflineUserRecord | null>(null);
    readonly isOpen = computed(() => !!this.user());
    readonly content = signal<OfflinePackage | null>(null);
    readonly records = signal<OfflineRecord[] | null>(null);
    readonly operations = signal<OpenOperation[]>([]);
    /** The time of the server. Moves on every few seconds. */
    readonly now = signal(0);
    readonly isExpired = computed(() => {
        const content = this.content();
        return !!content && this.now() - Date.parse(content.issuedAt) > LIFETIME;
    });
    /** Whether the data may be shown and worked with. What was done before can be sent in any case. */
    readonly canWork = computed(
        () => this.isOpen() && !!this.content() && !this.isExpired() && !this.device.isClockWrong()
    );

    /** What to do before the data are locked, such as saving what was typed. */
    readonly beforeLock = new Set<() => Promise<unknown>>();

    private readonly device = inject(OfflineDevice);
    private key: CryptoKey | null = null;
    private privateKey: CryptoKey | null = null;
    private lastUse = 0;
    private closeTab: (() => void) | null = null;
    private loading: Promise<void> = Promise.resolve();
    private isStarted = false;

    get dataKey(): CryptoKey {
        return this.key;
    }

    /** Once, by the offline pages. */
    async start(): Promise<void> {
        if (!this.isStarted) {
            this.isStarted = true;
            this.device.listen((message) => {
                if (message === 'active') {
                    this.lastUse = Date.now();
                } else if (message === 'changed') {
                    void this.device.load().then(() => this.reload());
                } else {
                    void this.close(message !== 'wiped')
                        .then(() => this.device.load())
                        .then(() => this.reload());
                }
            });
            for (const event of ['pointerdown', 'keydown']) {
                document.addEventListener(event, () => this.use(), { capture: true, passive: true });
            }
            document.addEventListener('visibilitychange', () => void this.tick());
            setInterval(() => void this.tick(), TICK);
        }
        await this.device.load();
        await this.tick();
        await this.reload();
    }

    /** A wrong PIN counts before it is tried, so that closing the browser does not give another try. */
    async unlock(userId: number, pin: string): Promise<UnlockResult> {
        return await navigator.locks.request(PIN_LOCK, async (): Promise<UnlockResult> => {
            const saved = await getRow('users', userId);
            if (!saved?.pin) {
                return 'lost';
            }
            const wrong = saved.pin.wrong + 1;
            await updateUser(userId, (user) => (user.pin.wrong = wrong));
            const raw = await unwrapWithPin(saved.pin, pin, this.device.record().wrapKey, userId);
            if (!raw) {
                const isLast = wrong >= MAX_WRONG_PINS;
                if (isLast) {
                    await updateUser(userId, (user) => (user.pin = null));
                }
                await this.reload();
                return isLast ? 'lost' : 'wrong';
            }
            await updateUser(userId, (user) => (user.pin.wrong = 0));
            this.key = await importKey(raw);
            raw.fill(0);
            this.privateKey = await openPrivateKey(this.key, saved.privateKey, userId);
            this.user.set(saved);
            this.use();
            this.holdOpen();
            await this.reload();
            return 'open';
        });
    }

    /** In all tabs. */
    async lock(): Promise<void> {
        await this.close();
        this.device.tell('lock');
    }

    /** Reads everything again. One after the other, so that an older state never replaces a newer one. */
    reload(): Promise<void> {
        this.loading = this.loading.then(
            () => this.read(),
            () => this.read()
        );
        return this.loading;
    }

    private async read(): Promise<void> {
        const users = await getRows('users');
        const operations = await getRows('operations');
        this.users.set(users);
        const waiting: Record<number, number> = {};
        for (const operation of operations.filter((o) => o.state === 'pending' || o.state === 'sent')) {
            waiting[operation.userId] = (waiting[operation.userId] ?? 0) + 1;
        }
        this.waiting.set(waiting);

        const userId = this.user()?.userId;
        const [key, privateKey] = [this.key, this.privateKey];
        if (!userId) {
            return;
        }
        const opened = await Promise.all(
            operations
                .filter((record) => record.userId === userId)
                .sort((a, b) => a.sequence - b.sequence)
                .map((record) => this.openOperation(key, record))
        );
        const saved = await getRow('packages', userId);
        const content = saved && (await unsealEnvelope<OfflinePackage>(privateKey, saved.sealed, `package|${userId}`));
        const medical = await getRow('medical', userId);
        const records =
            medical && medical.until > this.device.now()
                ? await unsealEnvelope<OfflineRecord[]>(privateKey, medical.sealed, `medical|${userId}`)
                : null;
        // Locked meanwhile
        if (this.key !== key) {
            return;
        }
        this.user.set(users.find((user) => user.userId === userId) ?? null);
        this.operations.set(opened);
        this.content.set(content ?? null);
        this.records.set(records);
    }

    private async openOperation(key: CryptoKey, record: OperationRecord): Promise<OpenOperation> {
        const { json, patientName } = await unseal<OperationContent>(key, record.sealed, `operation|${record.id}`);
        return { record, json, patientName, operation: JSON.parse(json) };
    }

    private async tick(): Promise<void> {
        if (!this.device.record()) {
            return;
        }
        await this.device.watchClock();
        this.now.set(this.device.now());
        if (this.isOpen() && Date.now() - this.lastUse > IDLE_LIMIT) {
            await this.close();
        }
        const over = (await getRows('medical')).filter((row) => row.until <= this.device.now());
        if (over.length && !this.device.isClockWrong()) {
            await transact(['medical'], (tx) => over.forEach((row) => tx.objectStore('medical').delete(row.userId)));
            await this.reload();
        }
    }

    private use(): void {
        const time = Date.now();
        // Something else may have kept the timer from running, such as the lid of a laptop
        if (this.isOpen() && this.lastUse && time - this.lastUse > IDLE_LIMIT) {
            void this.close();
            return;
        }
        if (this.isOpen() && time - this.lastUse > 5000) {
            this.device.tell('active');
        }
        this.lastUse = time;
    }

    private async close(savesFirst = true): Promise<void> {
        if (!this.isOpen()) {
            return;
        }
        const works = savesFirst ? [...this.beforeLock] : [];
        this.beforeLock.clear();
        await Promise.all(works.map((work) => work().catch(console.error)));
        this.key = this.privateKey = null;
        this.lastUse = 0;
        this.user.set(null);
        this.content.set(null);
        this.records.set(null);
        this.operations.set([]);
        this.closeTab?.();
        this.closeTab = null;
    }

    /** Until it is locked, no other tab wipes the data. */
    private holdOpen(): void {
        const closed = new Promise<void>((resolve) => (this.closeTab = resolve));
        void navigator.locks.request(OPEN_LOCK, { mode: 'shared' }, () => closed);
    }
}

import { computed, inject, Injectable, signal } from '@angular/core';
import * as moment from 'moment-timezone';
import { addDays, today } from '@shared/helpers/dates';
import { DeviceStatus } from '@shared/service-proxies/service-proxies';
import { OfflineApi, OfflineApiError } from './offline-api';
import {
    createDeviceKeys,
    createUserKeys,
    sealFor,
    sign,
    unwrapBackup,
    wrapBackup,
    wrapWithPin,
} from './offline-crypto';
import { getMeta, getRow, getRows, putMeta, transact, updateDevice, wipeAll } from './offline-db';
import { DeviceRecord, OfflinePackage, OfflineRecord, OfflineUserRecord } from './offline-types';

/** One tab at a time speaks for this browser. */
const DEVICE_LOCK = 'nabda-offline-sync';
/** Held by each tab that shows offline data: nothing is wiped while someone could still send their work from there. */
export const OPEN_LOCK = 'nabda-offline-open';
const CHANNEL = 'nabda-offline';
const CLOCK_TOLERANCE = 5 * 60_000;
/** How long a night session is worked on after its end, as on the server. */
const AFTER_SESSION = 3 * 3600_000;

export type OfflineMessage = 'changed' | 'lock' | 'active' | 'wiped';

interface DeviceState {
    deviceId: string;
    name: string;
    status: DeviceStatus;
    code?: number;
    branchId?: number;
    canBook: boolean;
    now: string;
}

/** This browser, as a device that may work without internet: who it is, and what it has downloaded. */
@Injectable({ providedIn: 'root' })
export class OfflineDevice {
    static readonly isSupported =
        window.isSecureContext &&
        !!window.indexedDB &&
        !!navigator.locks &&
        !!crypto.subtle &&
        !!window.BroadcastChannel;

    readonly record = signal<DeviceRecord | null>(null);
    readonly isApproved = computed(() => this.record()?.status === DeviceStatus.Approved);
    /** The clock of the computer went back, so nobody can tell how old the data are. Contact with the server mends it. */
    readonly isClockWrong = signal(false);
    /** It was registered for another clinic than that of the user who is signed in. */
    readonly isOfAnother = signal(false);

    private readonly api = inject(OfflineApi);
    private readonly channel = OfflineDevice.isSupported ? new BroadcastChannel(CHANNEL) : null;

    /** The clock of the server, as far as it is known. */
    now(): number {
        return Date.now() + (this.record()?.offset ?? 0);
    }

    /** To the other tabs. */
    tell(message: OfflineMessage): void {
        this.channel?.postMessage(message);
    }

    listen(heard: (message: OfflineMessage) => void): void {
        this.channel?.addEventListener('message', (event) => heard(event.data));
    }

    async load(): Promise<DeviceRecord | null> {
        this.record.set(OfflineDevice.isSupported ? ((await getMeta('device').catch(() => null)) ?? null) : null);
        return this.record();
    }

    /** Asks the doctor to approve this browser. */
    async register(name: string): Promise<void> {
        const keys = await createDeviceKeys();
        const state = await this.api.post<DeviceState>('OfflineDevice/Register', { name, publicKey: keys.publicKey });
        await wipeAll(); // What a device before this one has left
        await putMeta('device', {
            ...this.fromServer(state),
            deviceId: state.deviceId,
            signKey: keys.sign.privateKey,
            wrapKey: keys.wrap,
        } as DeviceRecord);
        // Asks the browser not to delete it when the disk is full
        await navigator.storage?.persist?.().catch(() => false);
        await this.load();
        this.tell('changed');
    }

    /** Says that this browser is here, and learns what the doctor has decided about it. */
    async contact(userId: number): Promise<void> {
        await this.alone(async () => {
            const pending = (await getRows('operations')).filter((o) => o.state === 'pending' || o.state === 'sent');
            try {
                const state = await this.api.post<DeviceState>('OfflineDevice/Contact', {
                    ...(await this.prove(userId)),
                    pendingCount: pending.length,
                });
                await updateDevice(this.fromServer(state));
                this.isClockWrong.set(false);
                this.isOfAnother.set(false);
            } catch (error) {
                this.isOfAnother.set(error instanceof OfflineApiError && error.kind === 'refused');
                throw error;
            }
        });
        await this.load();
    }

    /** Before anyone signs in: a device that was revoked deletes its data. */
    async check(): Promise<void> {
        if (!(await this.load())) {
            return;
        }
        const ask = async (isWiped: boolean) =>
            this.api.post<{ mustWipe: boolean }>(
                'OfflineDevice/CheckDevice',
                { ...(await this.prove(0)), isWiped },
                true
            );
        if ((await ask(false)).mustWipe && (await this.wipe())) {
            await ask(true);
            this.record.set(null);
        }
    }

    /** Whether somebody works with the offline data in any tab. */
    async isInUse(): Promise<boolean> {
        return navigator.locks.request(OPEN_LOCK, { ifAvailable: true }, async (lock) => !lock);
    }

    /** @returns False if another tab may still send work. It wipes afterwards. */
    async wipe(): Promise<boolean> {
        return navigator.locks.request(OPEN_LOCK, { ifAvailable: true }, async (lock) => {
            if (!lock) {
                return false;
            }
            await wipeAll();
            this.tell('wiped');
            return true;
        });
    }

    /** The data to work with, for a user who has a PIN. */
    async download(userId: number): Promise<void> {
        await this.alone(async () => {
            const user = await getRow('users', userId);
            if (!user || this.record()?.releasedOn === today()) {
                return;
            }
            const answer = await this.api.post<OfflinePackage & { records?: OfflineRecord[] }>(
                'OfflineSync/DownloadPackage',
                await this.prove(userId)
            );
            const { records, ...content } = answer;
            const issuedAt = Date.parse(content.issuedAt);
            const sealed = await sealFor(user.publicKey, content, `package|${userId}`);
            const medical = records && {
                userId,
                until: endOf(content),
                sealed: await sealFor(user.publicKey, records, `medical|${userId}`),
            };
            // What was sent is in the new data. Both change together, or it would be missing or there twice
            const operations = (await getRows('operations')).filter((o) => o.userId === userId && o.state === 'done');
            await transact(['packages', 'medical', 'operations'], (tx) => {
                tx.objectStore('packages').put({ userId, issuedAt, sealed });
                if (medical) {
                    tx.objectStore('medical').put(medical);
                } else {
                    tx.objectStore('medical').delete(userId);
                }
                operations.forEach((operation) => tx.objectStore('operations').delete(operation.id));
            });
        });
        this.tell('changed');
    }

    /**
     * Nobody has to wait for this browser. It keeps only what has not been sent.
     * @param isForToday Nothing is downloaded again before tomorrow.
     */
    async release(userId: number, isForToday: boolean): Promise<void> {
        await this.alone(async () => {
            // First: without internet the data are needed, and the server still counts on this browser
            await this.api.post('OfflineDevice/Release', await this.prove(userId));
            await transact(['packages', 'medical'], (tx) => {
                tx.objectStore('packages').clear();
                tx.objectStore('medical').clear();
            });
            if (isForToday) {
                await updateDevice({ releasedOn: today() });
            }
        });
        await this.load();
        this.tell('changed');
    }

    /** After all it goes on today. */
    async resume(userId: number): Promise<void> {
        await updateDevice({ releasedOn: undefined });
        await this.load();
        await this.download(userId);
    }

    /**
     * Sets the PIN of the user, for the first time or after it was lost.
     * @returns False if work was saved here that can no longer be opened. Then nothing was changed.
     */
    async setPin(userId: number, name: string, password: string, pin: string): Promise<boolean> {
        const { key } = await this.api.post<{ key: string }>('OfflineDevice/RecoverKey', {
            ...(await this.prove(userId)),
            password,
        });
        const saved = await getRow('users', userId);
        let raw = saved && (await unwrapBackup(saved.backup, key, userId));
        let user = saved;
        if (!raw) {
            if (saved && (await getRows('operations')).some((o) => o.userId === userId && o.state !== 'done')) {
                return false;
            }
            const created = await createUserKeys(userId);
            raw = created.raw;
            user = {
                userId,
                name,
                pin: null,
                backup: await wrapBackup(raw, key, userId),
                publicKey: created.publicKey,
                privateKey: created.privateKey,
                booked: {},
                refused: 0,
            } satisfies OfflineUserRecord;
        }
        user.name = name;
        user.pin = await wrapWithPin(raw, pin, this.record().wrapKey, userId);
        raw.fill(0);
        await transact(['users', 'packages', 'medical'], (tx) => {
            tx.objectStore('users').put(user);
            if (user !== saved) {
                // Closed with a key that is gone
                tx.objectStore('packages').delete(userId);
                tx.objectStore('medical').delete(userId);
            }
        });
        this.tell('changed');
        return true;
    }

    /** Call it often: it notices when the clock goes back, also while the application was closed. */
    async watchClock(): Promise<void> {
        const device = this.record();
        if (!device) {
            return;
        }
        const time = Date.now();
        if (time < device.lastTime - CLOCK_TOLERANCE) {
            this.isClockWrong.set(true);
            return;
        }
        if (time > device.lastTime) {
            this.record.set({ ...device, lastTime: time });
            await updateDevice({ lastTime: time });
        }
    }

    /** That a request comes from this browser. The server gives a new text to sign each time. */
    async prove(userId: number): Promise<{ deviceId: string; challenge: string; signature: string }> {
        const { deviceId, signKey } = this.record();
        const { challenge } = await this.api.getChallenge();
        return { deviceId, challenge, signature: await sign(signKey, `${deviceId}|${userId}|${challenge}`) };
    }

    alone<T>(work: () => Promise<T>): Promise<T> {
        return navigator.locks.request(DEVICE_LOCK, work) as Promise<T>;
    }

    private fromServer(state: DeviceState): Partial<DeviceRecord> {
        const { name, status, code, branchId, canBook, now } = state;
        const time = Date.now();
        return { name, status, code, branchId, canBook, offset: Date.parse(now) - time, lastTime: time };
    }
}

/** When its day is over: at midnight in Egypt, or later if a session runs that long. */
function endOf(content: OfflinePackage): number {
    const midnight = moment.tz(addDays(content.today, 1), 'Africa/Cairo').valueOf();
    const sessions = content.sessions.filter((s) => s.isToday).map((s) => Date.parse(s.endUtc) + AFTER_SESSION);
    return Math.max(midnight, ...sessions);
}

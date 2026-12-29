import { inject, Injectable, signal } from '@angular/core';
import { DeviceStatus } from '@shared/service-proxies/service-proxies';
import { OfflineApiError } from './offline-api';
import { getRow, getRows, updateUser } from './offline-db';
import { OfflineDevice } from './offline-device';
import { isUnsent } from './offline-types';

const EVERY = 60_000;
const SECOND_TRY = 10_000;
const DOWNLOAD_AFTER = 5 * 60_000;
const AFTER_CHANGE = 3_000;
const WAIT_FOR_ANSWER = 12 * 3600_000;
/** Failures in a row before the connection counts as lost. */
const FAILURES = 2;

/** Keeps the offline data of the user fresh while they work online, and notices when the connection is lost. */
@Injectable({ providedIn: 'root' })
export class OfflineKeeper {
    /** The server cannot be reached, and this user has data here to go on with. */
    readonly shouldOffer = signal(false);
    /** What this user did here without internet and is still not sent. Only their PIN can open it. */
    readonly unsent = signal(0);

    private readonly device = inject(OfflineDevice);
    private userId: number;
    private failures = 0;
    private timer: ReturnType<typeof setTimeout>;
    private changeTimer: ReturnType<typeof setTimeout>;
    private running = false;

    /** Once, by the portal, for the user who is signed in. */
    async start(userId: number): Promise<void> {
        if (!OfflineDevice.isSupported) {
            return;
        }
        this.userId = userId;
        this.device.listen((message) => {
            if (message === 'changed') {
                void this.device.load();
                void this.count();
            }
        });
        window.addEventListener('online', () => void this.run());
        window.addEventListener('offline', () => {
            this.failures = FAILURES;
            void this.offer();
        });
        abp.event.on('nabda.clinicChanged', () => {
            clearTimeout(this.changeTimer);
            this.changeTimer = setTimeout(() => void this.download(0), AFTER_CHANGE);
        });
        await this.device.load();
        await this.count();
        await this.run();
    }

    /** Contacts the server now, and then every minute. */
    async run(): Promise<void> {
        clearTimeout(this.timer);
        if (this.running) {
            return;
        }
        this.running = true;
        try {
            await this.contact();
        } finally {
            this.running = false;
            this.timer = setTimeout(() => void this.run(), this.failures === 1 ? SECOND_TRY : EVERY);
        }
    }

    /** The user sees what could not be applied. */
    async forgetRefused(): Promise<void> {
        if (!OfflineDevice.isSupported) {
            return;
        }
        await this.device.load();
        if (this.device.record()) {
            await updateUser(this.userId, (user) => (user.refused = 0));
            this.device.tell('changed');
        }
    }

    /** Before signing out: nobody has to wait for this browser if everything was sent. Never holds up the user for long. */
    async leave(): Promise<void> {
        const work = async () => {
            if (
                !this.userId ||
                !this.device.isApproved() ||
                this.device.isOfAnother() ||
                (await this.device.isInUse())
            ) {
                return;
            }
            if (!(await getRows('operations')).some((o) => isUnsent(o.state))) {
                await this.device.release(this.userId, false);
            }
        };
        const patience = new Promise<void>((resolve) => setTimeout(resolve, 3000));
        await Promise.race([work(), patience]).catch(() => {});
    }

    private async count(): Promise<void> {
        const operations = await getRows('operations');
        this.unsent.set(operations.filter((o) => o.userId === this.userId && isUnsent(o.state)).length);
    }

    private async contact(): Promise<void> {
        if (!this.device.record()) {
            return;
        }
        try {
            await this.device.contact(this.userId);
            this.failures = 0;
            this.shouldOffer.set(false);
            if (this.device.record()?.status === DeviceStatus.Revoked) {
                await this.device.check();
                return;
            }
            await this.download(DOWNLOAD_AFTER);
        } catch (error) {
            if (error instanceof OfflineApiError && error.kind === 'unreachable') {
                this.failures++;
                await this.offer();
            }
        }
    }

    /** @param age How old the data must be, in milliseconds. */
    private async download(age: number): Promise<void> {
        if (!this.device.isApproved()) {
            return;
        }
        const saved = await getRow('packages', this.userId);
        const isUnclear = (await getRows('operations')).some((o) => o.userId === this.userId && o.state === 'sent');
        if (saved && isUnclear && this.device.now() - saved.issuedAt < WAIT_FOR_ANSWER) {
            return; // The new data may have that work in them already, and it would be shown twice
        }
        if (!saved || this.device.now() - saved.issuedAt >= age) {
            // The next contact tries again
            await this.device.download(this.userId).catch(() => {});
        }
    }

    private async offer(): Promise<void> {
        const canOpen = !!(await getRow('packages', this.userId)) && !!(await getRow('users', this.userId));
        this.shouldOffer.set(this.failures >= FAILURES && canOpen);
    }
}

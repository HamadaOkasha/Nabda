import { ChangeDetectionStrategy, Component, computed, effect, inject, Injector, OnInit, signal } from '@angular/core';
import { BsModalService } from 'ngx-bootstrap/modal';
import { AppComponentBase } from '@shared/app-component-base';
import { AppConsts } from '@shared/AppConsts';
import { AuthSessionService } from '@shared/auth/auth-session.service';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { formatInstant } from '@shared/helpers/dates';
import { OfflineDevice } from '@shared/offline/offline-device';
import { OfflineSession } from '@shared/offline/offline-session';
import { OfflineWork } from '@shared/offline/offline-work';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { OfflineDaysComponent } from './offline-days.component';
import { OfflinePendingComponent } from './offline-pending.component';
import { OfflineTodayComponent } from './offline-today.component';
import { PinFormComponent } from './pin-form.component';

type Tab = 'today' | 'days' | 'pending';

/** The part of the portal that works without internet. It needs no session, only the PIN of a user of this browser. */
@Component({
    templateUrl: './offline.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [
        ...FORM_IMPORTS,
        LocalizePipe,
        OfflineDaysComponent,
        OfflinePendingComponent,
        OfflineTodayComponent,
        PinFormComponent,
    ],
})
export class OfflineComponent extends AppComponentBase implements OnInit {
    readonly device = inject(OfflineDevice);
    readonly session = inject(OfflineSession);
    readonly work = inject(OfflineWork);

    readonly isReady = signal(false);
    readonly tab = signal<Tab>('today');
    readonly tabs: { key: Tab; label: string }[] = [
        { key: 'today', label: 'TodayQueue' },
        { key: 'days', label: 'NextDays' },
        { key: 'pending', label: 'UnsentWork' },
    ];
    readonly userId = signal<number | null>(null);
    readonly chosen = computed(() => this.session.users().find((user) => user.userId === this.userId()) ?? null);
    readonly isUnlocking = signal(false);
    readonly isWrong = signal(false);
    readonly isSettingPin = signal(false);
    /** Why there is nothing to see, although the PIN was right. */
    readonly obstacle = computed(() => {
        if (this.device.isClockWrong()) {
            return 'OfflineClockWrong';
        }
        if (this.session.isExpired()) {
            return 'OfflineExpired';
        }
        return this.session.content() ? null : 'OfflineNothingDownloaded';
    });
    readonly issuedAt = computed(() => {
        const time = this.session.content()?.issuedAt;
        return time ? formatInstant({ toDate: () => new Date(time) }) : '';
    });
    readonly loginUrl = AppConsts.loginUrl;
    readonly homeUrl = AppConsts.homeUrl;
    readonly devicesUrl = AppConsts.homeUrl.replace(/home$/, 'devices');
    readonly conflictsUrl = AppConsts.homeUrl.replace(/home$/, 'sync-conflicts');
    pin = '';

    constructor(injector: Injector) {
        super(injector);
        const modals = inject(BsModalService);
        inject(AuthSessionService).isIndependent = true;
        effect(() => {
            if (!this.session.isOpen()) {
                // Nothing stays on the screen
                modals.hide();
                (window as unknown as { Swal?: { close(): void } }).Swal?.close();
            }
        });
    }

    async ngOnInit(): Promise<void> {
        await this.session.start();
        const users = this.session.users();
        this.userId.set(users.length === 1 ? users[0].userId : null);
        this.isReady.set(true);
        this.work.start();
        await this.work.refresh();
    }

    choose(userId: number): void {
        this.userId.set(userId);
        this.isWrong.set(false);
        this.isSettingPin.set(false);
    }

    async pinSaved(): Promise<void> {
        await this.session.reload();
        this.isWrong.set(false);
        this.isSettingPin.set(false);
    }

    async unlock(): Promise<void> {
        const pin = this.pin;
        this.pin = '';
        this.isUnlocking.set(true);
        this.isWrong.set(false);
        try {
            const result = await this.session.unlock(this.userId(), pin);
            this.isWrong.set(result === 'wrong');
            if (result === 'open') {
                this.tab.set('today');
                void this.work.refresh(true);
            }
        } finally {
            this.isUnlocking.set(false);
        }
    }

    lock(): void {
        void this.session.lock();
    }

    /** Back to the portal. What is unsent stays here, so say so. */
    leave(): void {
        const go = () => {
            void this.session.lock().then(() => (location.href = this.homeUrl));
        };
        const count = this.work.unsent().length;
        if (!count) {
            go();
            return;
        }
        this.message.confirm(this.l('LeaveOfflineQuestion', count), undefined, (isSure: boolean) => isSure && go());
    }
}

import { ChangeDetectionStrategy, Component, inject, Injector, OnInit, signal } from '@angular/core';
import { Observable, of } from 'rxjs';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { formatInstant, today } from '@shared/helpers/dates';
import { LoadedPage } from '@shared/loaded-page';
import { OfflineApiError } from '@shared/offline/offline-api';
import { keepSnapshot } from '@shared/offline/offline-boot';
import { getRow } from '@shared/offline/offline-db';
import { OfflineDevice } from '@shared/offline/offline-device';
import { OfflineKeeper } from '@shared/offline/offline-keeper';
import { InstantPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    DeviceDto,
    DeviceDtoListResultDto,
    DeviceStatus,
    Int64EntityDto,
    OfflineDeviceServiceProxy,
} from '@shared/service-proxies/service-proxies';
import { PinFormComponent } from '../offline/pin-form.component';
import { SetupDialogs } from '../setup/setup-dialogs.service';
import { ApproveDeviceDialogComponent } from './approve-device-dialog.component';

/** Working without internet: this browser, and for the doctor all those of the clinic. */
@Component({
    templateUrl: './devices.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, InstantPipe, LocalizePipe, PageStateComponent, PinFormComponent],
})
export class DevicesComponent extends LoadedPage<DeviceDtoListResultDto | null> implements OnInit {
    readonly device = inject(OfflineDevice);
    readonly isSupported = OfflineDevice.isSupported;
    readonly canManage = this.isGranted('Clinic.Devices');
    readonly userId = this.appSession.userId;
    readonly userName = this.appSession.getShownName();
    /** Whether this user can open the offline data here. Null until it is known. */
    readonly hasPin = signal<boolean | null>(null);
    readonly isSettingPin = signal(false);
    readonly issuedAt = signal('');
    readonly working = signal(false);
    readonly DeviceStatus = DeviceStatus;
    readonly badges: Record<DeviceStatus, string> = {
        [DeviceStatus.Pending]: 'badge-warning',
        [DeviceStatus.Approved]: 'badge-success',
        [DeviceStatus.Revoked]: 'badge-secondary',
    };
    name = '';

    private readonly keeper = inject(OfflineKeeper);
    private readonly service = inject(OfflineDeviceServiceProxy);
    private readonly dialogs = inject(SetupDialogs);

    constructor(injector: Injector) {
        super(injector);
    }

    get isReleased(): boolean {
        return this.device.record()?.releasedOn === today();
    }

    override ngOnInit(): void {
        super.ngOnInit();
        this.device.listen(() => void this.readUser());
        void this.refresh();
    }

    async refresh(): Promise<void> {
        if (this.isSupported) {
            await this.device.load();
            await this.keeper.run();
            await this.readUser();
        }
    }

    register(): void {
        void this.act(async () => {
            await this.device.register(this.name.trim());
            await keepSnapshot();
            this.reload();
        });
    }

    /** Then the data are downloaded at once, so that the device is ready. */
    pinSaved(): void {
        this.isSettingPin.set(false);
        void this.act(() => this.device.resume(this.userId));
    }

    release(): void {
        void this.act(() => this.device.release(this.userId, true));
    }

    resume(): void {
        void this.act(() => this.device.resume(this.userId));
    }

    open(): void {
        location.href = 'offline';
    }

    approve(device: DeviceDto): void {
        this.dialogs.open(ApproveDeviceDialogComponent, { device }, () => {
            this.reload();
            void this.refresh();
        });
    }

    stopWaiting(device: DeviceDto): void {
        this.ask('StopWaitingQuestion', device.name, () =>
            this.run(this.service.stopWaiting(new Int64EntityDto({ id: device.id })))
        );
    }

    revoke(device: DeviceDto): void {
        const question = device.pendingCount ? 'RevokeDeviceWithWorkQuestion' : 'RevokeDeviceQuestion';
        this.message.confirm(this.l(question, device.name, device.pendingCount), undefined, (isSure: boolean) => {
            if (isSure) {
                this.run(this.service.revoke(new Int64EntityDto({ id: device.id })));
            }
        });
    }

    protected load(): Observable<DeviceDtoListResultDto | null> {
        return this.canManage ? this.service.getAll() : of(new DeviceDtoListResultDto({ items: [] }));
    }

    private async readUser(): Promise<void> {
        const user = await getRow('users', this.userId);
        const saved = await getRow('packages', this.userId);
        this.hasPin.set(!!user?.pin);
        this.issuedAt.set(saved ? formatInstant({ toDate: () => new Date(saved.issuedAt) }) : '');
    }

    private async act(work: () => Promise<unknown>): Promise<void> {
        this.working.set(true);
        try {
            await work();
        } catch (error) {
            const { kind, message } = error as OfflineApiError;
            this.message.error(kind === 'refused' && message ? message : this.l('ServerNotAnswering'));
        } finally {
            await this.readUser();
            this.working.set(false);
        }
    }
}

import { ChangeDetectionStrategy, Component, inject, Injector, signal } from '@angular/core';
import { PaginatorModule } from 'primeng/paginator';
import { Observable } from 'rxjs';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { PagedPage } from '@shared/paged-page';
import { OfflineKeeper } from '@shared/offline/offline-keeper';
import { InstantPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    OfflineOperationType,
    SyncConflictDto,
    SyncConflictDtoPagedResultDto,
    SyncConflictServiceProxy,
    SyncConflictStatus,
    SyncReason,
} from '@shared/service-proxies/service-proxies';
import { SetupDialogs } from '../setup/setup-dialogs.service';
import { SyncConflictDialogComponent } from './sync-conflict-dialog.component';

/** What was done without internet and could not be applied by itself. */
@Component({
    templateUrl: './sync-conflicts.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [InstantPipe, LocalizePipe, PageStateComponent, PaginatorModule],
})
export class SyncConflictsComponent extends PagedPage<SyncConflictDto> {
    readonly isClosed = signal(false);
    readonly Type = OfflineOperationType;
    readonly Reason = SyncReason;
    readonly Status = SyncConflictStatus;

    private readonly service = inject(SyncConflictServiceProxy);
    private readonly dialogs = inject(SetupDialogs);
    private readonly keeper = inject(OfflineKeeper);

    constructor(injector: Injector) {
        super(injector);
    }

    show(isClosed: boolean): void {
        this.isClosed.set(isClosed);
        this.data.set(null);
        this.changePage(0);
    }

    open(conflict: SyncConflictDto): void {
        this.dialogs.open(SyncConflictDialogComponent, { id: conflict.id }, () => this.reload());
    }

    override reload(): void {
        super.reload();
        void this.keeper.forgetRefused();
    }

    protected fetch(max: number, skip: number): Observable<SyncConflictDtoPagedResultDto> {
        return this.service.getAll(this.isClosed(), max, skip);
    }
}

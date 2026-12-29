import { ChangeDetectionStrategy, Component, computed, inject, Injector } from '@angular/core';
import { AppComponentBase } from '@shared/app-component-base';
import { formatInstant } from '@shared/helpers/dates';
import { OfflineSession } from '@shared/offline/offline-session';
import { OpenOperation } from '@shared/offline/offline-types';
import { OfflineWork } from '@shared/offline/offline-work';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { OfflineOperationType } from '@shared/service-proxies/service-proxies';

/** What was done here and is not on the server yet. */
@Component({
    selector: 'app-offline-pending',
    templateUrl: './offline-pending.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [LocalizePipe],
})
export class OfflinePendingComponent extends AppComponentBase {
    readonly work = inject(OfflineWork);
    readonly user = inject(OfflineSession).user;
    readonly unsendable = computed(() => this.session.operations().filter((o) => o.record.state === 'refused'));
    readonly Type = OfflineOperationType;

    private readonly session = inject(OfflineSession);

    constructor(injector: Injector) {
        super(injector);
    }

    timeOf(operation: OpenOperation): string {
        return formatInstant({ toDate: () => new Date(operation.operation.executedAt) });
    }

    discard(operation: OpenOperation): void {
        this.message.confirm(this.l('DiscardOfflineQuestion'), undefined, (isSure: boolean) => {
            if (isSure) {
                void this.work.discard(operation.record.id);
            }
        });
    }
}

import { ChangeDetectionStrategy, Component, Injector } from '@angular/core';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { OfflineItem } from '@shared/offline/offline-view';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { OfflineOperationType } from '@shared/service-proxies/service-proxies';
import { OfflineDialog } from './offline-dialog';

@Component({
    templateUrl: '../queue/urgent-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalFooterComponent, AbpModalHeaderComponent, LocalizePipe],
})
export class OfflineUrgentDialogComponent extends OfflineDialog {
    item: OfflineItem;
    reason = '';

    constructor(injector: Injector) {
        super(injector);
    }

    get patientName(): string {
        return this.item.patientName;
    }

    save(): void {
        void this.submit(() =>
            this.work.add(this.item, { type: OfflineOperationType.SetUrgent, urgentReason: this.reason.trim() })
        );
    }
}

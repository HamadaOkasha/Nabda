import { ChangeDetectionStrategy, Component, Injector, OnInit } from '@angular/core';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { OfflineItem } from '@shared/offline/offline-view';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { OfflineOperationType } from '@shared/service-proxies/service-proxies';
import { OfflineDialog } from './offline-dialog';

/** Money that the patient has paid in cash. */
@Component({
    templateUrl: './offline-cash-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalFooterComponent, AbpModalHeaderComponent, LocalizePipe],
})
export class OfflineCashDialogComponent extends OfflineDialog implements OnInit {
    item: OfflineItem;
    amount: number | null = null;
    /** Not known without the permission to see payments. Then the server checks it. */
    remaining: number | null = null;

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit(): void {
        if (this.item.price != null) {
            this.remaining = this.item.price - (this.item.paid ?? 0);
            this.amount = this.remaining;
        }
    }

    save(): void {
        void this.submit(() =>
            this.work.add(this.item, { type: OfflineOperationType.CashPayment, amount: Number(this.amount) })
        );
    }
}

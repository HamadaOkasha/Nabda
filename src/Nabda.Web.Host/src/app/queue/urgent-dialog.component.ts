import { ChangeDetectionStrategy, Component, EventEmitter, inject, Injector, signal } from '@angular/core';
import { BsModalRef } from 'ngx-bootstrap/modal';
import { AppComponentBase } from '@shared/app-component-base';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { MarkUrgentDto, QueueServiceProxy } from '@shared/service-proxies/service-proxies';

@Component({
    templateUrl: './urgent-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe],
})
export class UrgentDialogComponent extends AppComponentBase {
    entryId: number;
    patientName: string;
    onSave = new EventEmitter<void>();

    readonly bsModalRef = inject(BsModalRef);
    readonly saving = signal(false);
    reason = '';

    private readonly queue = inject(QueueServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    save(): void {
        this.saving.set(true);
        this.queue.markUrgent(new MarkUrgentDto({ id: this.entryId, reason: this.reason })).subscribe({
            next: () => {
                this.bsModalRef.hide();
                this.onSave.emit();
            },
            error: () => this.saving.set(false),
        });
    }
}

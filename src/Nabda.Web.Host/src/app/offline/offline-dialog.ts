import { Directive, HostListener, inject, Injector, signal } from '@angular/core';
import { BsModalRef } from 'ngx-bootstrap/modal';
import { AppComponentBase } from '@shared/app-component-base';
import { OfflineWork } from '@shared/offline/offline-work';

/** A dialog that saves one thing in this browser. */
@Directive()
export abstract class OfflineDialog extends AppComponentBase {
    readonly bsModalRef = inject(BsModalRef);
    readonly saving = signal(false);
    protected readonly work = inject(OfflineWork);

    constructor(injector: Injector) {
        super(injector);
    }

    @HostListener('document:keydown.escape')
    close(): void {
        if (!this.saving()) {
            this.bsModalRef.hide();
        }
    }

    /** Closes only once it is on the disk. */
    protected async submit(action: () => Promise<unknown>): Promise<void> {
        this.saving.set(true);
        try {
            await action();
            this.notify.success(this.l('SavedOnThisDevice'));
            this.bsModalRef.hide();
        } catch (error) {
            console.error(error);
            this.message.error(this.l('OfflineSaveFailed'));
        } finally {
            this.saving.set(false);
        }
    }
}

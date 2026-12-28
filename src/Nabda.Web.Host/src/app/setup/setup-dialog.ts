import { DestroyRef, Directive, EventEmitter, inject, Injector, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { BsModalRef } from 'ngx-bootstrap/modal';
import { Observable } from 'rxjs';
import { finalize } from 'rxjs/operators';
import { AppComponentBase } from '@shared/app-component-base';

/** What every dialog that saves one thing does. */
@Directive()
export abstract class SetupDialog extends AppComponentBase {
    onSave = new EventEmitter<void>();

    readonly bsModalRef = inject(BsModalRef);
    readonly saving = signal(false);
    private readonly destroyed = inject(DestroyRef);

    constructor(injector: Injector) {
        super(injector);
    }

    close(): void {
        this.bsModalRef.hide();
    }

    /** Stays open when it fails or when the user changes their mind. */
    protected submit(action: Observable<unknown>, message = 'SavedSuccessfully'): void {
        this.saving.set(true);
        action
            .pipe(
                finalize(() => this.saving.set(false)),
                takeUntilDestroyed(this.destroyed)
            )
            .subscribe({
                next: () => {
                    this.notify.success(this.l(message));
                    this.close();
                    this.onSave.emit();
                },
                error: () => {},
            });
    }
}

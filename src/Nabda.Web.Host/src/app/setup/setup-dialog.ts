import { DestroyRef, Directive, EventEmitter, HostListener, inject, Injector, signal } from '@angular/core';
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

    /** Not while saving: the server would go on, and the list would not show what it did. */
    @HostListener('document:keydown.escape')
    close(): void {
        if (!this.saving()) {
            this.bsModalRef.hide();
        }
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
                    this.bsModalRef.hide();
                    this.onSave.emit();
                },
                error: () => {},
            });
    }
}

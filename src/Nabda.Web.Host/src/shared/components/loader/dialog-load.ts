import { DestroyRef, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { BsModalRef } from 'ngx-bootstrap/modal';
import { Observable } from 'rxjs';

/**
 * For what a dialog needs before it can be saved. Call in a field initializer.
 * A failed load says why and closes the dialog; a closed dialog drops its load.
 */
export function injectDialogLoad() {
    const modal = inject(BsModalRef);
    const destroyRef = inject(DestroyRef);

    return <T>(load: Observable<T>, next: (result: T) => void): void => {
        load.pipe(takeUntilDestroyed(destroyRef)).subscribe({
            next,
            error: (error: { status?: number }) => {
                // The HTTP layer shows a popup for every answer from the server, but not for no answer
                if (error.status === 0) {
                    abp.message.error(abp.localization.localize('LoadFailed', 'Nabda'));
                }
                // Closing the modal moves focus to the button behind it: take it back to the popup
                modal.onHidden?.subscribe(() => document.querySelector<HTMLElement>('.swal2-confirm')?.focus());
                modal.hide();
            },
        });
    };
}

import { EventEmitter, inject, Injectable, Type } from '@angular/core';
import { BsModalRef, BsModalService } from 'ngx-bootstrap/modal';

interface SavingDialog {
    onSave: EventEmitter<void>;
}

/** Opens a dialog and calls back after it has saved something. */
@Injectable({ providedIn: 'root' })
export class SetupDialogs {
    private readonly modals = inject(BsModalService);

    open<T extends SavingDialog>(component: Type<T>, initialState: Partial<T>, saved: () => void): BsModalRef<T> {
        // A click beside the dialog must not lose what was typed
        const dialog = this.modals.show(component, {
            class: 'modal-lg',
            ignoreBackdropClick: true,
            // The dialog listens to Escape itself, because it must not close while it saves
            keyboard: false,
            initialState,
        });
        dialog.content.onSave.subscribe(saved);
        return dialog;
    }
}

import { EventEmitter, inject, Injectable, Type } from '@angular/core';
import { BsModalService } from 'ngx-bootstrap/modal';

interface SavingDialog {
    onSave: EventEmitter<void>;
}

/** Opens a dialog and calls back after it has saved something. */
@Injectable({ providedIn: 'root' })
export class SetupDialogs {
    private readonly modals = inject(BsModalService);

    open<T extends SavingDialog>(component: Type<T>, initialState: Partial<T>, saved: () => void): void {
        // A click beside the dialog must not lose what was typed
        this.modals
            .show(component, { class: 'modal-lg', ignoreBackdropClick: true, initialState })
            .content.onSave.subscribe(saved);
    }
}

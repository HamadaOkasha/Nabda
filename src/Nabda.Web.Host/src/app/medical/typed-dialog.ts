import { Directive, Injector } from '@angular/core';
import { SetupDialog } from '../setup/setup-dialog';

/** A dialog with long texts: closing it asks first if they would be lost. */
@Directive()
export abstract class TypedDialog extends SetupDialog {
    private before = '';
    private isAsking = false;

    constructor(injector: Injector) {
        super(injector);
    }

    protected get isTyped(): boolean {
        return this.typed() !== this.before;
    }

    override close(): void {
        if (this.saving() || this.isAsking) {
            return;
        }
        if (!this.isTyped) {
            super.close();
            return;
        }
        this.isAsking = true;
        this.message.confirm(this.l('DiscardTypedQuestion'), undefined, (isSure: boolean) => {
            // The Escape that answers the question reaches this dialog too
            setTimeout(() => (this.isAsking = false));
            if (isSure) {
                super.close();
            }
        });
    }

    /** Call when the form shows what is saved. */
    protected remember(): void {
        this.before = this.typed();
    }

    /** All that the user can type, as one text. */
    protected abstract typed(): string;
}

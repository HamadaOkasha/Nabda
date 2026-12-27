import { Attribute, Directive, forwardRef, OnDestroy } from '@angular/core';
import { AbstractControl, NG_VALIDATORS, ValidationErrors, Validator } from '@angular/forms';
import { Subscription } from 'rxjs';

/** For the confirming field: `validateEqual` names the field it must repeat. */
@Directive({
    selector:
        // tslint:disable-next-line:directive-selector
        '[validateEqual][formControlName],[validateEqual][formControl],[validateEqual][ngModel]',
    providers: [
        {
            provide: NG_VALIDATORS,
            useExisting: forwardRef(() => EqualValidator),
            multi: true,
        },
    ],
    standalone: true,
})
export class EqualValidator implements Validator, OnDestroy {
    private changes: Subscription;

    constructor(@Attribute('validateEqual') public validateEqual: string) {}

    validate(control: AbstractControl): ValidationErrors | null {
        const other = control.root.get(this.validateEqual);
        // The other field may change after this one was filled in
        this.changes ??= other?.valueChanges.subscribe(() => control.updateValueAndValidity());

        return other && control.value !== other.value ? { validateEqual: true } : null;
    }

    ngOnDestroy(): void {
        this.changes?.unsubscribe();
    }
}

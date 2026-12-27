import {
    booleanAttribute,
    Directive,
    ElementRef,
    forwardRef,
    inject,
    input,
    numberAttribute,
    OnChanges,
    Type,
} from '@angular/core';
import { AbstractControl, NG_VALIDATORS, ValidationErrors, Validator } from '@angular/forms';

const provideValidator = (type: () => Type<Validator>) => ({
    provide: NG_VALIDATORS,
    useExisting: forwardRef(type),
    multi: true,
});

/** A required text of only spaces is missing: the server rejects it too. */
@Directive({
    selector:
        'input[required][ngModel], input[required][formControlName], input[required][formControl], ' +
        'textarea[required][ngModel], textarea[required][formControlName], textarea[required][formControl]',
    providers: [provideValidator(() => NotBlankValidator)],
    standalone: true,
})
export class NotBlankValidator implements Validator, OnChanges {
    // [required]="false" matches the selector too
    readonly required = input(false, { transform: booleanAttribute });
    private element = inject<ElementRef<HTMLInputElement>>(ElementRef).nativeElement;
    private onChange: () => void;

    validate({ value }: AbstractControl): ValidationErrors | null {
        return this.required() &&
            this.element.type !== 'checkbox' &&
            typeof value === 'string' &&
            value &&
            !value.trim()
            ? { required: true }
            : null;
    }

    registerOnValidatorChange(onChange: () => void): void {
        this.onChange = onChange;
    }

    ngOnChanges(): void {
        this.onChange?.();
    }
}

/** Like maxlength, without the attribute that silently cuts what is typed or pasted. */
@Directive({
    selector: '[maxChars][ngModel], [maxChars][formControlName], [maxChars][formControl]',
    providers: [provideValidator(() => MaxCharsValidator)],
    standalone: true,
})
export class MaxCharsValidator implements Validator, OnChanges {
    readonly maxChars = input.required({ transform: numberAttribute });
    private onChange: () => void;

    validate({ value }: AbstractControl): ValidationErrors | null {
        const actualLength = value?.length ?? 0;
        return actualLength > this.maxChars() ? { maxlength: { requiredLength: this.maxChars(), actualLength } } : null;
    }

    registerOnValidatorChange(onChange: () => void): void {
        this.onChange = onChange;
    }

    ngOnChanges(): void {
        this.onChange?.();
    }
}

@Directive({
    selector: '[emailFormat][ngModel], [emailFormat][formControlName], [emailFormat][formControl]',
    providers: [provideValidator(() => EmailFormatValidator)],
    standalone: true,
})
export class EmailFormatValidator implements Validator {
    validate({ value }: AbstractControl): ValidationErrors | null {
        // Linear time, whatever the length
        return value && !/^[^@\s]+@[^@\s]+\.[^@\s.]+$/.test(value) ? { email: true } : null;
    }
}

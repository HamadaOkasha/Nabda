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
import { formatDay } from '@shared/helpers/dates';

const provideValidator = (type: () => Type<Validator>) => ({
    provide: NG_VALIDATORS,
    useExisting: forwardRef(type),
    multi: true,
});

const MOBILE = /^(\+20|0020|0)1[0125][0-9]{8}$/;
const LANDLINE = /^(\+20|0020|0)([2-9][0-9]{7,8}|13[0-9]{7})$/;

const CONTACT_HOSTS = {
    WhatsApp: ['wa.me', 'whatsapp.com'],
    Facebook: ['facebook.com', 'fb.com', 'fb.me'],
    Instagram: ['instagram.com'],
    TikTok: ['tiktok.com'],
    YouTube: ['youtube.com', 'youtu.be'],
};
export type ContactLinkName = 'Phone' | keyof typeof CONTACT_HOSTS;

/** Spaces are allowed anywhere in a phone number, and Arabic or Persian digits are accepted. */
function plainDigits(value: unknown): string {
    return String(value ?? '')
        .replace(/\s/g, '')
        .replace(/[\u0660-\u0669\u06F0-\u06F9]/g, (digit) => String(digit.charCodeAt(0) % 16));
}

/** People copy it without its start. */
function withScheme(text: string): string {
    return text.includes('://') ? text : 'https://' + text;
}

/** An Arabic letter takes six characters in the address that is stored. */
function tooLong(text: string): ValidationErrors | null {
    return new URL(withScheme(text)).href.length > 300 ? { maxlength: { requiredLength: 300 } } : null;
}

/** Copied with or without its https:// at the start. */
function isPageOn(text: string, hosts: string[]): boolean {
    const address = withScheme(text);
    if (/\s/.test(text) || !URL.canParse(address)) {
        return false;
    }
    const { protocol, hostname, port, username, password, pathname, search } = new URL(address);
    return (
        protocol === 'https:' &&
        !port &&
        !username &&
        !password &&
        pathname + search !== '/' &&
        hosts.some((host) => hostname === host || hostname.endsWith('.' + host))
    );
}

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

/** Angular checks min and max of numbers only, and takes a half-typed day for an empty field. */
@Directive({
    selector: 'input[type=date][ngModel], input[type=date][formControlName], input[type=date][formControl]',
    providers: [provideValidator(() => DayValidator)],
    standalone: true,
    host: {
        '[attr.min]': 'min() || null',
        '[attr.max]': 'max() || null',
        '(input)': 'checkTyped()',
        '(keyup)': 'checkTyped()',
        '(blur)': 'checkTyped()',
    },
})
export class DayValidator implements Validator, OnChanges {
    readonly min = input<string>();
    readonly max = input<string>();
    private element = inject<ElementRef<HTMLInputElement>>(ElementRef).nativeElement;
    private wasBad = false;
    private onChange: () => void;

    validate({ value }: AbstractControl): ValidationErrors | null {
        this.wasBad = this.element.validity.badInput;
        // The browser reads a year of two digits as it is: 0026
        if (this.wasBad || (value && value < '1000')) {
            return { day: true };
        }
        if (value && this.min() && value < this.min()) {
            return { firstDay: { day: formatDay(this.min()) } };
        }
        return value && this.max() && value > this.max() ? { lastDay: { day: formatDay(this.max()) } } : null;
    }

    registerOnValidatorChange(onChange: () => void): void {
        this.onChange = onChange;
    }

    ngOnChanges(): void {
        this.onChange?.();
    }

    /** The value stays empty while a day is half typed, so Angular does not look again. */
    checkTyped(): void {
        if (this.element.validity.badInput !== this.wasBad) {
            this.onChange?.();
        }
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

/**
 * Egyptian mobile numbers, and with phoneFormat="any" landlines with their area code too.
 * Accepts what PhoneNumbers on the server accepts: keep them in step.
 */
@Directive({
    selector: '[phoneFormat][ngModel], [phoneFormat][formControlName], [phoneFormat][formControl]',
    providers: [provideValidator(() => PhoneFormatValidator)],
    standalone: true,
})
export class PhoneFormatValidator implements Validator {
    readonly phoneFormat = input('');

    validate({ value }: AbstractControl): ValidationErrors | null {
        const text = plainDigits(value);
        if (!text || MOBILE.test(text)) {
            return null;
        }
        if (this.phoneFormat() !== 'any') {
            return { phone: true };
        }
        return LANDLINE.test(text) ? null : { anyPhone: true };
    }
}

/**
 * How visitors reach Nabda: a number, or an address on the site of the network that it names.
 * Accepts what ContactLinks on the server accepts: keep them in step.
 */
@Directive({
    selector: '[contactLink][ngModel], [contactLink][formControlName], [contactLink][formControl]',
    providers: [provideValidator(() => ContactLinkValidator)],
    standalone: true,
})
export class ContactLinkValidator implements Validator {
    readonly contactLink = input.required<ContactLinkName>();
    /** Its name in the language of the page, for the message. */
    readonly network = input('');

    validate({ value }: AbstractControl): ValidationErrors | null {
        const text = String(value ?? '').trim();
        const name = this.contactLink();
        if (!text) {
            return null;
        }
        if (name === 'Phone') {
            const number = plainDigits(text);
            return MOBILE.test(number) || LANDLINE.test(number) || /^1[5-9][0-9]{3}$/.test(number)
                ? null
                : { contactPhone: true };
        }
        if (name === 'WhatsApp') {
            if (MOBILE.test(plainDigits(text))) {
                return null;
            }
            return isPageOn(text, CONTACT_HOSTS.WhatsApp) ? tooLong(text) : { contactWhatsApp: true };
        }
        return isPageOn(text, CONTACT_HOSTS[name]) ? tooLong(text) : { contactLink: { network: this.network() } };
    }
}

/** Pounds and piastres. */
@Directive({
    selector: '[money][ngModel], [money][formControlName], [money][formControl]',
    providers: [provideValidator(() => MoneyValidator)],
    standalone: true,
})
export class MoneyValidator implements Validator {
    validate({ value }: AbstractControl): ValidationErrors | null {
        return value == null || value === '' || Number(Number(value).toFixed(2)) === Number(value)
            ? null
            : { money: true };
    }
}

/** For numbers that the server keeps without a fraction. */
@Directive({
    selector: '[wholeNumber][ngModel], [wholeNumber][formControlName], [wholeNumber][formControl]',
    providers: [provideValidator(() => WholeNumberValidator)],
    standalone: true,
})
export class WholeNumberValidator implements Validator {
    validate({ value }: AbstractControl): ValidationErrors | null {
        return value == null || value === '' || Number.isInteger(value) ? null : { whole: true };
    }
}

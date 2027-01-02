import {
    afterNextRender,
    Component,
    ElementRef,
    Injector,
    Input,
    OnChanges,
    OnDestroy,
    signal,
    SimpleChanges,
} from '@angular/core';
import { AbstractControl, AbstractControlDirective } from '@angular/forms';
import { Subscription } from 'rxjs';
import { AppComponentBase } from '@shared/app-component-base';
import { AbpValidationError } from './abp-validation.api';

let nextId = 0;

/** Shows the first error of a field once it was left, and marks the field itself. */
@Component({
    selector: 'abp-validation-summary',
    templateUrl: './abp-validation.summary.component.html',
    standalone: true,
})
export class AbpValidationSummaryComponent extends AppComponentBase implements OnChanges, OnDestroy {
    @Input() control: AbstractControl | AbstractControlDirective;
    /** The field's element. A template reference to a component, such as p-select, works too. */
    @Input() controlEl: HTMLElement | ElementRef<HTMLElement> | { el: ElementRef<HTMLElement> };

    readonly errorId = `validation-error-${nextId++}`;
    readonly errorText = signal('');

    defaultValidationErrors: Partial<AbpValidationError>[] = [
        // Before required: a half-typed day has no value
        { name: 'day', localizationKey: 'ValidationDay' },
        { name: 'firstDay', localizationKey: 'ValidationFirstDay', propertyKey: 'day' },
        { name: 'lastDay', localizationKey: 'ValidationLastDay', propertyKey: 'day' },
        { name: 'required', localizationKey: 'ThisFieldIsRequired' },
        {
            name: 'minlength',
            localizationKey: 'PleaseEnterAtLeastNCharacter',
            propertyKey: 'requiredLength',
        },
        {
            name: 'maxlength',
            localizationKey: 'PleaseEnterNoMoreThanNCharacter',
            propertyKey: 'requiredLength',
        },
        {
            name: 'email',
            localizationKey: 'InvalidEmailAddress',
        },
        {
            name: 'phone',
            localizationKey: 'InvalidPhoneNumber',
        },
        {
            name: 'anyPhone',
            localizationKey: 'BranchPhoneInvalid',
        },
        { name: 'contactPhone', localizationKey: 'ContactPhoneInvalid' },
        { name: 'contactWhatsApp', localizationKey: 'ContactWhatsAppInvalid' },
        { name: 'contactLink', localizationKey: 'ContactLinkInvalid', propertyKey: 'network' },
        {
            name: 'whole',
            localizationKey: 'ValidationWhole',
        },
        {
            name: 'money',
            localizationKey: 'ValidationMoney',
        },
        {
            name: 'min',
            localizationKey: 'ValidationMin',
            propertyKey: 'min',
        },
        {
            name: 'max',
            localizationKey: 'ValidationMax',
            propertyKey: 'max',
        },
        {
            name: 'pattern',
            localizationKey: 'InvalidPattern',
            propertyKey: 'requiredPattern',
        },
        {
            name: 'validateEqual',
            localizationKey: 'PairsDoNotMatch',
        },
    ];
    validationErrors = <AbpValidationError[]>this.defaultValidationErrors;

    private events: Subscription;

    constructor(injector: Injector) {
        super(injector);
        // The field's own attributes, such as required, are set after this component starts
        afterNextRender(() => this.update());
    }

    private get abstractControl(): AbstractControl {
        return this.control instanceof AbstractControl ? this.control : this.control.control;
    }

    private get element(): HTMLElement {
        const target: any = this.controlEl;
        return target.el?.nativeElement ?? target.nativeElement ?? target;
    }

    @Input() set customValidationErrors(val: AbpValidationError[]) {
        if (val && val.length > 0) {
            const defaults = this.defaultValidationErrors.filter(
                (defaultValidationError) =>
                    !val.find((customValidationError) => customValidationError.name === defaultValidationError.name)
            );
            this.validationErrors = <AbpValidationError[]>[...defaults, ...val];
        }
    }

    // Runs again when a rebuilt form hands over another control
    ngOnChanges(changes: SimpleChanges) {
        if (!changes.control && !changes.controlEl) {
            return;
        }

        this.events?.unsubscribe();
        this.element.setAttribute('data-validation', '');
        // Value, status and touched changes, also those made by code
        this.events = this.abstractControl.events.subscribe(() => this.update());
        this.update();
    }

    ngOnDestroy() {
        this.events?.unsubscribe();
    }

    private update(): void {
        const control = this.abstractControl;
        const element = this.element;
        const message = control.invalid && control.touched ? this.getValidationErrorMessage(control.errors) : '';
        this.errorText.set(message);

        element.classList.toggle('is-invalid', !!message);
        this.setAttribute('aria-invalid', message ? 'true' : null);
        this.setAttribute('aria-required', element.hasAttribute('required') ? 'true' : null);

        // A hint may describe the field too
        const describedBy = (element.getAttribute('aria-describedby') ?? '')
            .split(' ')
            .filter((id) => id && id !== this.errorId);
        if (message) {
            describedBy.push(this.errorId);
        }
        this.setAttribute('aria-describedby', describedBy.join(' ') || null);
    }

    private setAttribute(name: string, value: string | null): void {
        if (value === null) {
            this.element.removeAttribute(name);
        } else {
            this.element.setAttribute(name, value);
        }
    }

    private getValidationErrorMessage(errors: Record<string, any>): string {
        // The server's text is already in the user's language
        if (errors.server) {
            return errors.server;
        }

        const error = this.validationErrors.find((e) => errors[e.name]);
        if (!error) {
            return this.l('InvalidPattern');
        }

        const propertyValue = errors[error.name][error.propertyKey];
        return propertyValue != null ? this.l(error.localizationKey, propertyValue) : this.l(error.localizationKey);
    }
}

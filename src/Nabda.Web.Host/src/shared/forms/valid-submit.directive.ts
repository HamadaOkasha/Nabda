import {
    afterNextRender,
    ChangeDetectorRef,
    contentChildren,
    DestroyRef,
    Directive,
    ElementRef,
    inject,
    Injector,
    output,
} from '@angular/core';
import { FormGroupDirective, NgControl, NgForm } from '@angular/forms';
import { TabDirective } from 'ngx-bootstrap/tabs';
import { Subscription } from 'rxjs';
import { filter, take } from 'rxjs/operators';
import { AppConsts } from '@shared/AppConsts';
import { ServerErrorTarget, serverErrors, ServerValidationError } from './server-errors';

/**
 * `(validSubmit)` fires only for a valid form. An invalid one shows every error
 * and focuses the first bad field, opening its tab.
 */
@Directive({
    selector: 'form[validSubmit]',
    standalone: true,
})
export class ValidSubmitDirective implements ServerErrorTarget {
    readonly validSubmit = output<void>();

    private form = inject(NgForm, { self: true, optional: true }) ?? inject(FormGroupDirective, { self: true });
    private controls = contentChildren(NgControl, { descendants: true });
    private elements = contentChildren<NgControl, ElementRef<HTMLElement>>(NgControl, {
        descendants: true,
        read: ElementRef,
    });
    private tabs = contentChildren(TabDirective, { descendants: true });
    private injector = inject(Injector);
    private cd = inject(ChangeDetectorRef);
    private host = inject<ElementRef<HTMLFormElement>>(ElementRef).nativeElement;
    private waiting: Subscription | null = null;

    constructor() {
        this.form.ngSubmit.subscribe(() => this.submit());
        inject(DestroyRef).onDestroy(() => {
            this.waiting?.unsubscribe();
            if (serverErrors.active === this) {
                serverErrors.active = null;
            }
        });
    }

    showServerErrors(errors: ServerValidationError[]): ServerValidationError[] {
        let first: HTMLElement;

        const rest = errors.filter((error) => {
            const field = this.findField(error.members ?? []);
            if (!field) {
                return true;
            }

            field.control.setErrors({ ...field.control.errors, server: error.message });
            field.control.markAsTouched();
            first ??= field.element;
            return false;
        });

        if (first) {
            this.reveal(first);
        }

        return rest;
    }

    /** By the whole path, such as items[1].name, and else by the last part of the name. */
    private findField(members: string[]) {
        // Only a field with a validation summary can show a message
        const fields = this.fields()
            .filter(({ element }) => element.hasAttribute('data-validation'))
            .sort((a, b) => b.path.length - a.path.length);
        const names = members.map((member) => member.replace(/\[(\d+)\]/g, '.$1').toLowerCase());

        return (
            fields.find(({ path }) => names.some((name) => name === path || name.endsWith(`.${path}`))) ??
            fields.find(({ leaf }) => names.some((name) => name.split('.').pop() === leaf))
        );
    }

    private submit(): void {
        if (this.waiting) {
            return;
        }

        const fields = this.fields();
        for (const { control } of fields) {
            if (control.hasError('server')) {
                control.updateValueAndValidity();
            }
        }
        this.form.control.markAllAsTouched();

        if (this.form.control.pending) {
            this.submitWhenSettled();
            return;
        }

        const bad = fields.find(({ control }) => control.invalid);
        if (bad) {
            this.reveal(bad.element);
        } else if (this.form.control.invalid) {
            this.revealUnknown();
        } else {
            serverErrors.active = this;
            this.validSubmit.emit();
        }
    }

    private submitWhenSettled(): void {
        this.waiting = this.form.control.statusChanges
            .pipe(
                filter((status) => status !== 'PENDING'),
                take(1)
            )
            .subscribe(() => {
                this.waiting = null;
                this.submit();
            });

        // A validator started without events would never report back: start it again
        const pending = this.fields().filter(({ control }) => control.pending);
        for (const control of pending.length ? pending.map((field) => field.control) : [this.form.control]) {
            control.updateValueAndValidity();
        }
    }

    /** The bad value is in a child component, or no single field is at fault. */
    private revealUnknown(): void {
        this.cd.markForCheck();
        // The ng-invalid classes are only up to date after the next render
        afterNextRender(
            () => {
                const element = this.host.querySelector<HTMLElement>(
                    '.is-invalid, input.ng-invalid, select.ng-invalid, textarea.ng-invalid, ' +
                        '[name].ng-invalid, [formcontrolname].ng-invalid'
                );
                if (element) {
                    this.reveal(element);
                }
                // Without its own message the field would leave the user guessing
                if (!element?.classList.contains('is-invalid')) {
                    abp.message.warn(
                        abp.localization.localize(
                            'CheckEnteredData',
                            AppConsts.localization.defaultLocalizationSourceName
                        )
                    );
                }
            },
            { injector: this.injector }
        );
    }

    private fields() {
        const elements = this.elements();
        return this.controls()
            .map((directive, i) => ({
                control: directive.control,
                path: (directive.path ?? []).join('.').toLowerCase(),
                leaf: String(directive.name).toLowerCase(),
                element: elements[i].nativeElement,
            }))
            .filter((field) => field.control);
    }

    private reveal(element: HTMLElement): void {
        const tab = this.tabs().find((t) => t.elementRef.nativeElement.contains(element));
        if (tab) {
            tab.active = true;
        }
        this.cd.markForCheck();

        // The tab has to be on screen before it can take focus
        afterNextRender(
            () => {
                // A custom component is not focusable itself
                const inner = element.querySelector<HTMLElement>('input, select, textarea, [tabindex]');
                const target = element.matches('input, select, textarea') ? element : (inner ?? element);
                target.focus({ preventScroll: true });
                element.scrollIntoView({ block: 'center' });
            },
            { injector: this.injector }
        );
    }
}

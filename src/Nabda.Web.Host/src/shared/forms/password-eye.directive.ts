import { AfterViewInit, Directive, ElementRef, inject } from '@angular/core';
import { AppConsts } from '../AppConsts';

/**
 * Puts a button in every password field that shows what was typed. Only some browsers have their own, and it does not
 * follow the direction of the page.
 */
@Directive({
    selector: 'input[type=password]',
    standalone: true,
    host: { class: 'password-input', spellcheck: 'false', autocapitalize: 'off' },
})
export class PasswordEyeDirective implements AfterViewInit {
    private readonly input: HTMLInputElement = inject(ElementRef).nativeElement;

    ngAfterViewInit(): void {
        const button = document.createElement('button');
        const icon = document.createElement('i');
        const show = (isShown: boolean) => {
            this.input.type = isShown ? 'text' : 'password';
            icon.className = isShown ? 'fas fa-eye-slash' : 'fas fa-eye';
            button.setAttribute('aria-pressed', String(isShown));
        };

        button.type = 'button';
        button.className = 'password-eye';
        button.setAttribute(
            'aria-label',
            abp.localization.localize('ShowPassword', AppConsts.localization.defaultLocalizationSourceName)
        );
        icon.setAttribute('aria-hidden', 'true');
        button.append(icon);
        button.addEventListener('click', () => show(this.input.type === 'password'));
        show(false);

        // An input group already keeps its parts on one line
        if (!this.input.parentElement.classList.contains('input-group')) {
            const box = document.createElement('div');
            box.className = 'password-box';
            this.input.replaceWith(box);
            box.append(this.input);
        }
        this.input.after(button);
    }
}

import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { LocalizePipe } from '@shared/pipes/localize.pipe';

/** The languages beside each other, with the one in use marked. One tap changes it. */
@Component({
    selector: 'app-language-switch',
    template: `
        <div class="language-switch" role="group" [attr.aria-label]="'Language' | localize">
            @for (language of languages; track language.name) {
                <button
                    type="button"
                    [attr.lang]="language.name"
                    [attr.aria-pressed]="language.name === (changingTo() ?? current)"
                    [disabled]="!!changingTo()"
                    (click)="choose(language.name)">
                    {{ language.displayName }}
                </button>
            }
        </div>
    `,
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [LocalizePipe],
})
export class LanguageSwitchComponent {
    /** Marked at once, while the page is still on its way. */
    readonly changingTo = input<string | null>(null);
    readonly chosen = output<string>();
    readonly languages = abp.localization.languages.filter((language) => !language.isDisabled);
    readonly current = abp.localization.currentLanguage.name;

    choose(name: string): void {
        if (name !== this.current) {
            this.chosen.emit(name);
        }
    }
}

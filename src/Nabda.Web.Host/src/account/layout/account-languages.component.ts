import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { LanguageSwitchComponent } from '@shared/components/language-switch/language-switch.component';
import { chooseBeforeSignIn } from '@shared/helpers/LanguageDirection';

@Component({
    selector: 'account-languages',
    templateUrl: './account-languages.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [LanguageSwitchComponent],
})
export class AccountLanguagesComponent {
    readonly changingTo = signal<string | null>(null);

    changeLanguage(languageName: string): void {
        this.changingTo.set(languageName);
        chooseBeforeSignIn(languageName);
        location.reload();
    }
}

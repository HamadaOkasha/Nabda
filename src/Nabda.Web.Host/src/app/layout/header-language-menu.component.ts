import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { LanguageSwitchComponent } from '@shared/components/language-switch/language-switch.component';
import { forgetChoiceBeforeSignIn, rememberLanguage } from '@shared/helpers/LanguageDirection';
import { ChangeUserLanguageDto, ProfileServiceProxy } from '@shared/service-proxies/service-proxies';

@Component({
    selector: 'header-language-menu',
    templateUrl: './header-language-menu.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [LanguageSwitchComponent],
})
export class HeaderLanguageMenuComponent {
    readonly changingTo = signal<string | null>(null);
    private readonly profile = inject(ProfileServiceProxy);

    changeLanguage(languageName: string): void {
        this.changingTo.set(languageName);
        this.profile.changeLanguage(new ChangeUserLanguageDto({ languageName })).subscribe({
            next: () => {
                forgetChoiceBeforeSignIn();
                rememberLanguage(languageName);
                window.location.reload();
            },
            // The HTTP layer has already told the user
            error: () => this.changingTo.set(null),
        });
    }
}

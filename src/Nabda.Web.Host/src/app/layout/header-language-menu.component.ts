import { Component, ChangeDetectionStrategy, OnInit, Injector } from '@angular/core';
import { AppComponentBase } from '@shared/app-component-base';
import { rememberLanguage } from '@shared/helpers/LanguageDirection';
import { ProfileServiceProxy, ChangeUserLanguageDto } from '@shared/service-proxies/service-proxies';
import { filter as _filter } from 'lodash-es';
import { BsDropdownDirective, BsDropdownToggleDirective, BsDropdownMenuDirective } from 'ngx-bootstrap/dropdown';

@Component({
    selector: 'header-language-menu',
    templateUrl: './header-language-menu.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [BsDropdownDirective, BsDropdownToggleDirective, BsDropdownMenuDirective],
})
export class HeaderLanguageMenuComponent extends AppComponentBase implements OnInit {
    languages: abp.localization.ILanguageInfo[];
    currentLanguage: abp.localization.ILanguageInfo;

    constructor(
        injector: Injector,
        private _profileService: ProfileServiceProxy
    ) {
        super(injector);
    }

    ngOnInit() {
        this.languages = _filter(this.localization.languages, (l) => !l.isDisabled);
        this.currentLanguage = this.localization.currentLanguage;
    }

    changeLanguage(languageName: string): void {
        const input = new ChangeUserLanguageDto();
        input.languageName = languageName;

        this._profileService.changeLanguage(input).subscribe(() => {
            rememberLanguage(languageName);

            window.location.reload();
        });
    }
}

import { Component, OnInit, Injector, ChangeDetectionStrategy } from '@angular/core';
import { AppComponentBase } from '@shared/app-component-base';
import { rememberLanguage } from '@shared/helpers/LanguageDirection';
import { filter as _filter } from 'lodash-es';

@Component({
    selector: 'account-languages',
    templateUrl: './account-languages.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
})
export class AccountLanguagesComponent extends AppComponentBase implements OnInit {
    languages: abp.localization.ILanguageInfo[];
    currentLanguage: abp.localization.ILanguageInfo;

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit() {
        this.languages = _filter(this.localization.languages, (l) => !l.isDisabled);
        this.currentLanguage = this.localization.currentLanguage;
    }

    changeLanguage(languageName: string): void {
        rememberLanguage(languageName);

        location.reload();
    }
}

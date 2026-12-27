import { Component, Injector, ChangeDetectorRef } from '@angular/core';
import { AbpSessionService } from 'abp-ng2-module';
import { AppComponentBase } from '@shared/app-component-base';
import { accountModuleAnimation } from '@shared/animations/routerTransition';
import { AppAuthService } from '@shared/auth/app-auth.service';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { FORM_IMPORTS } from '@shared/forms/form-imports';

@Component({
    templateUrl: './login.component.html',
    animations: [accountModuleAnimation()],
    standalone: true,
    imports: [...FORM_IMPORTS, LocalizePipe],
})
export class LoginComponent extends AppComponentBase {
    submitting = false;

    constructor(
        injector: Injector,
        public authService: AppAuthService,
        private _sessionService: AbpSessionService,
        private cd: ChangeDetectorRef
    ) {
        super(injector);
    }

    get multiTenancySideIsTeanant(): boolean {
        return this._sessionService.tenantId > 0;
    }

    login(): void {
        this.submitting = true;
        this.authService.authenticate(() => {
            this.submitting = false;
            this.cd.markForCheck();
        });
    }
}

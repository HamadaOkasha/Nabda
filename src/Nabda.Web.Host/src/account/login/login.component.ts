import { Component, Injector, ChangeDetectorRef } from '@angular/core';
import { AppComponentBase } from '@shared/app-component-base';
import { AppConsts } from '@shared/AppConsts';
import { accountModuleAnimation } from '@shared/animations/routerTransition';
import { AppAuthService } from '@shared/auth/app-auth.service';
import { RouterLink } from '@angular/router';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { LoginResultModel, PortalLoginModel, SelectClinicModel } from '@shared/service-proxies/service-proxies';

@Component({
    templateUrl: './login.component.html',
    animations: [accountModuleAnimation()],
    standalone: true,
    imports: [...FORM_IMPORTS, RouterLink, LocalizePipe],
})
export class LoginComponent extends AppComponentBase {
    readonly website = AppConsts.publicHomeUrl;
    submitting = false;
    model = new PortalLoginModel({ login: '', password: '', rememberMe: false, deviceName: undefined });
    /** Set when the password fits several accounts: the second step. */
    choice: LoginResultModel;

    constructor(
        injector: Injector,
        private _authService: AppAuthService,
        private cd: ChangeDetectorRef
    ) {
        super(injector);
    }

    login(): void {
        this.submitting = true;
        this._authService.login(this.model).subscribe({
            next: (result) => {
                if (result.requiresClinicChoice) {
                    this.choice = result;
                    this.submitting = false;
                    this.cd.markForCheck();
                }
            },
            error: () => this.backToPassword(),
        });
    }

    selectClinic(accountId: number): void {
        this.submitting = true;
        const model = new SelectClinicModel({ ticket: this.choice.ticket, accountId });
        // A ticket works once, so a failure starts again with the password
        this._authService.selectClinic(model).subscribe({ error: () => this.backToPassword() });
    }

    backToPassword(): void {
        this.choice = undefined;
        this.submitting = false;
        this.cd.markForCheck();
    }
}

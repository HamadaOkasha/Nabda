import { Component, Injector, ChangeDetectorRef } from '@angular/core';
import { finalize } from 'rxjs/operators';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { AuthSessionService } from '@shared/auth/auth-session.service';
import { AppComponentBase } from '@shared/app-component-base';
import { ChangePasswordDto, ProfileServiceProxy } from '@shared/service-proxies/service-proxies';
import { AbpValidationError } from '@shared/components/validation/abp-validation.api';
import { FormsModule } from '@angular/forms';
import { AbpValidationSummaryComponent } from '../../../shared/components/validation/abp-validation.summary.component';
import { EqualValidator } from '../../../shared/directives/equal-validator.directive';
import { LocalizePipe } from '@shared/pipes/localize.pipe';

@Component({
    templateUrl: './change-password.component.html',
    animations: [appModuleAnimation()],
    standalone: true,
    imports: [FormsModule, AbpValidationSummaryComponent, EqualValidator, LocalizePipe],
})
export class ChangePasswordComponent extends AppComponentBase {
    saving = false;
    changePasswordDto = new ChangePasswordDto();
    confirmNewPasswordValidationErrors: Partial<AbpValidationError>[] = [
        {
            name: 'validateEqual',
            localizationKey: 'PasswordsDoNotMatch',
        },
    ];

    constructor(
        injector: Injector,
        private profileServiceProxy: ProfileServiceProxy,
        private _session: AuthSessionService,
        private cd: ChangeDetectorRef
    ) {
        super(injector);
    }

    changePassword() {
        this.saving = true;

        this.profileServiceProxy
            .changePassword(this.changePasswordDto)
            .pipe(
                finalize(() => {
                    this.saving = false;
                    this.cd.markForCheck();
                })
            )
            .subscribe((success) => {
                if (success) {
                    // The server has ended every session of the account, so this one asks to sign in again
                    abp.message.success(this.l('PasswordChangedSuccessfully')).then(() => this._session.end());
                }
            });
    }
}

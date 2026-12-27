import { Component, Injector, ChangeDetectorRef } from '@angular/core';
import { Router } from '@angular/router';
import { finalize } from 'rxjs/operators';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { AppComponentBase } from '@shared/app-component-base';
import { ChangePasswordDto, ProfileServiceProxy } from '@shared/service-proxies/service-proxies';
import { AbpValidationError } from '@shared/components/validation/abp-validation.api';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { FORM_IMPORTS } from '@shared/forms/form-imports';

@Component({
    templateUrl: './change-password.component.html',
    animations: [appModuleAnimation()],
    standalone: true,
    imports: [...FORM_IMPORTS, LocalizePipe],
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
        private router: Router,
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
                    abp.message.success(this.l('PasswordChangedSuccessfully'));
                    this.router.navigate(['/']);
                }
            });
    }
}

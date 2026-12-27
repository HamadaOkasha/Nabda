import { ChangeDetectorRef, Component, Injector, OnDestroy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { finalize } from 'rxjs/operators';
import { accountModuleAnimation } from '@shared/animations/routerTransition';
import { AppComponentBase } from '@shared/app-component-base';
import { AppConsts } from '@shared/AppConsts';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    PasswordResetServiceProxy,
    RequestResetCodeModel,
    SetForgottenPasswordModel,
    VerifyResetCodeModel,
} from '@shared/service-proxies/service-proxies';
import { AbpValidationError } from '@shared/components/validation/abp-validation.api';
import { AbpValidationSummaryComponent } from '../../shared/components/validation/abp-validation.summary.component';
import { EqualValidator } from '../../shared/directives/equal-validator.directive';

/** Three steps: the phone number, the code sent to it, the new password. */
@Component({
    templateUrl: './forgot-password.component.html',
    animations: [accountModuleAnimation()],
    standalone: true,
    imports: [FormsModule, RouterLink, AbpValidationSummaryComponent, EqualValidator, LocalizePipe],
})
export class ForgotPasswordComponent extends AppComponentBase implements OnDestroy {
    step: 'phone' | 'code' | 'password' = 'phone';
    submitting = false;
    phone = '';
    code = '';
    newPassword = '';
    confirmPassword = '';
    secondsToResend = 0;

    // The server has the exact rule and answers with the same message
    phoneErrors = [{ name: 'pattern', localizationKey: 'InvalidPhoneNumber', propertyKey: '' }];
    codeErrors = [{ name: 'pattern', localizationKey: 'EnterSixDigitCode', propertyKey: '' }];
    confirmErrors: Partial<AbpValidationError>[] = [{ name: 'validateEqual', localizationKey: 'PasswordsDoNotMatch' }];

    private reference: string;
    private proof: string;
    private countdown: ReturnType<typeof setInterval>;

    constructor(
        injector: Injector,
        private _passwordResetService: PasswordResetServiceProxy,
        private cd: ChangeDetectorRef
    ) {
        super(injector);
    }

    ngOnDestroy(): void {
        clearInterval(this.countdown);
    }

    requestCode(): void {
        const model = new RequestResetCodeModel({ client: 'portal', phone: this.phone, captchaToken: undefined });

        this.submit(this._passwordResetService.requestCode(model), (result) => {
            this.reference = result.reference;
            this.code = '';
            this.step = 'code';
            this.startCountdown(result.resendAfterSeconds);
        });
    }

    verifyCode(): void {
        const model = new VerifyResetCodeModel({
            client: 'portal',
            reference: this.reference,
            phone: this.phone,
            code: this.code,
        });

        this.submit(this._passwordResetService.verifyCode(model), (result) => {
            this.proof = result.proof;
            this.step = 'password';
        });
    }

    setPassword(): void {
        const model = new SetForgottenPasswordModel({
            client: 'portal',
            proof: this.proof,
            newPassword: this.newPassword,
        });

        this.submit(this._passwordResetService.setPassword(model), () => {
            abp.message.success(this.l('PasswordChangedSuccessfully')).then(() => {
                // Every session of the account has ended, this browser's too
                location.href = AppConsts.appBaseUrl;
            });
        });
    }

    restart(): void {
        clearInterval(this.countdown);
        this.step = 'phone';
        this.proof = this.reference = undefined;
        this.newPassword = this.confirmPassword = '';
    }

    /** The server's errors are shown by ABP. */
    private submit<T>(request: Observable<T>, onSuccess: (result: T) => void): void {
        this.submitting = true;
        request
            .pipe(
                finalize(() => {
                    this.submitting = false;
                    this.cd.markForCheck();
                })
            )
            .subscribe({ next: onSuccess, error: () => {} });
    }

    private startCountdown(seconds: number): void {
        clearInterval(this.countdown);
        const end = Date.now() + seconds * 1000;
        const tick = () => {
            this.secondsToResend = Math.max(Math.ceil((end - Date.now()) / 1000), 0);
            if (this.secondsToResend === 0) {
                clearInterval(this.countdown);
            }

            this.cd.markForCheck();
        };

        this.countdown = setInterval(tick, 1000);
        tick();
    }
}

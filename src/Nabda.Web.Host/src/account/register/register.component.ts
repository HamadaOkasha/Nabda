import { ChangeDetectionStrategy, Component, inject, Injector, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { finalize } from 'rxjs/operators';
import { accountModuleAnimation } from '@shared/animations/routerTransition';
import { AppComponentBase } from '@shared/app-component-base';
import { AppAuthService } from '@shared/auth/app-auth.service';
import { AbpValidationError } from '@shared/components/validation/abp-validation.api';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { Countdown } from '@shared/helpers/countdown';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    DoctorRegistrationServiceProxy,
    PublicSpecialtyDto,
    RegisterDoctorInput,
    SendOtpInput,
    SpecialtyServiceProxy,
    VerifyOtpInput,
} from '@shared/service-proxies/service-proxies';

/** Three steps: the phone number, the code sent to it, the doctor's details. */
@Component({
    templateUrl: './register.component.html',
    animations: [accountModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, RouterLink, LocalizePipe],
})
export class RegisterComponent extends AppComponentBase implements OnInit {
    readonly step = signal<'phone' | 'code' | 'details'>('phone');
    readonly submitting = signal(false);
    readonly specialties = signal<PublicSpecialtyDto[]>([]);
    readonly resend = new Countdown();
    readonly isArabic = abp.localization.currentLanguage.name === 'ar';

    phoneNumber = '';
    code = '';
    fullName = '';
    specialtyId: number | null = null;
    contactEmail = '';
    password = '';
    confirmPassword = '';

    readonly codeErrors = [{ name: 'pattern', localizationKey: 'EnterSixDigitCode', propertyKey: '' }];
    readonly confirmErrors: Partial<AbpValidationError>[] = [
        { name: 'validateEqual', localizationKey: 'PasswordsDoNotMatch' },
    ];

    private reference: string;
    private proof: string;
    private readonly registration = inject(DoctorRegistrationServiceProxy);
    private readonly specialtyService = inject(SpecialtyServiceProxy);
    private readonly auth = inject(AppAuthService);

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit(): void {
        this.loadSpecialties();
    }

    loadSpecialties(): void {
        this.specialtyService.getActiveList().subscribe({
            next: (result) => this.specialties.set(result.items),
            error: () => {},
        });
    }

    sendCode(): void {
        const input = new SendOtpInput({ phoneNumber: this.phoneNumber, captchaToken: undefined });
        this.submit(this.registration.sendOtp(input), (result) => {
            this.reference = result.reference;
            this.code = '';
            this.step.set('code');
            this.resend.start(result.resendAfterSeconds);
        });
    }

    verifyCode(): void {
        const input = new VerifyOtpInput({
            reference: this.reference,
            phoneNumber: this.phoneNumber,
            code: this.code,
        });
        this.submit(this.registration.verifyOtp(input), (result) => {
            this.proof = result.proof;
            this.step.set('details');
            if (!this.specialties().length) {
                this.loadSpecialties();
            }
        });
    }

    register(): void {
        const input = new RegisterDoctorInput({
            proof: this.proof,
            fullName: this.fullName,
            password: this.password,
            specialtyId: this.specialtyId,
            contactEmail: this.contactEmail || undefined,
        });
        this.submit(this.auth.register(input), () => {});
    }

    restart(): void {
        this.resend.stop();
        this.proof = this.reference = undefined;
        this.password = this.confirmPassword = '';
        this.step.set('phone');
    }

    /** The server's errors are shown by ABP. */
    private submit<T>(request: Observable<T>, onSuccess: (result: T) => void): void {
        this.submitting.set(true);
        request.pipe(finalize(() => this.submitting.set(false))).subscribe({ next: onSuccess, error: () => {} });
    }
}

import { ChangeDetectionStrategy, Component, inject, Injector, input, output, signal } from '@angular/core';
import { AppComponentBase } from '@shared/app-component-base';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { OfflineApi, OfflineApiError } from '@shared/offline/offline-api';
import { OfflineDevice } from '@shared/offline/offline-device';
import { LocalizePipe } from '@shared/pipes/localize.pipe';

/** Sets the PIN that opens the offline data of a user. Needs internet and their password. */
@Component({
    selector: 'app-pin-form',
    templateUrl: './pin-form.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, LocalizePipe],
})
export class PinFormComponent extends AppComponentBase {
    readonly userId = input.required<number>();
    readonly name = input.required<string>();
    readonly done = output<void>();

    readonly saving = signal(false);
    readonly error = signal('');
    readonly patternError = [{ name: 'pattern', localizationKey: 'PinPattern' }];
    password = '';
    pin = '';
    repeated = '';

    private readonly device = inject(OfflineDevice);
    private readonly api = inject(OfflineApi);

    constructor(injector: Injector) {
        super(injector);
    }

    async save(): Promise<void> {
        if (isEasy(this.pin)) {
            this.error.set(this.l('PinTooEasy'));
            return;
        }
        this.saving.set(true);
        this.error.set('');
        try {
            const signedIn = await this.api.signIn();
            if (signedIn !== this.userId()) {
                this.error.set(this.l('SignInAsUser', this.name()));
                return;
            }
            const isSaved = await this.device.setPin(this.userId(), this.name(), this.password, this.pin);
            if (isSaved) {
                this.password = this.pin = this.repeated = '';
                this.done.emit();
            } else {
                this.error.set(this.l('OfflineWorkCannotBeOpened'));
            }
        } catch (error) {
            const { kind, message } = error as OfflineApiError;
            this.error.set(kind === 'refused' && message ? message : this.l('ServerNotAnswering'));
        } finally {
            this.saving.set(false);
        }
    }
}

/** The same digit six times, or six in a row. */
function isEasy(pin: string): boolean {
    return /^(\d)\1+$/.test(pin) || '01234567890'.includes(pin) || '09876543210'.includes(pin);
}

import { ChangeDetectionStrategy, Component, computed, inject, Injector, signal } from '@angular/core';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { today } from '@shared/helpers/dates';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    ClinicActivationServiceProxy,
    ClinicDto,
    PlatformPaymentMethod,
    RefundDoctorInput,
} from '@shared/service-proxies/service-proxies';
import { SetupDialog } from '../setup/setup-dialog';

/** Records that a rejected doctor got the whole payment back. */
@Component({
    templateUrl: './refund-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe],
})
export class RefundDialogComponent extends SetupDialog {
    clinic: ClinicDto;

    readonly PlatformPaymentMethod = PlatformPaymentMethod;
    readonly today = today();
    readonly methods = [
        PlatformPaymentMethod.InstaPay,
        PlatformPaymentMethod.Wallet,
        PlatformPaymentMethod.BankTransfer,
        PlatformPaymentMethod.Cash,
    ];
    readonly method = signal<PlatformPaymentMethod | null>(null);
    readonly needsReference = computed(() => this.method() !== null && this.method() !== PlatformPaymentMethod.Cash);
    referenceNumber = '';
    refundedOn = this.today;
    note = '';

    private readonly service = inject(ClinicActivationServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    save(): void {
        this.submit(
            this.service.refund(
                new RefundDoctorInput({
                    doctorId: this.clinic.doctorId,
                    method: this.method(),
                    referenceNumber: this.needsReference() ? this.referenceNumber : undefined,
                    refundedOn: this.refundedOn,
                    note: this.note || undefined,
                })
            )
        );
    }
}

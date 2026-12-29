import { ChangeDetectionStrategy, Component, inject, Injector } from '@angular/core';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { RequestKey } from '@shared/helpers/request-key';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { AddChargeDto, AppointmentPaymentServiceProxy } from '@shared/service-proxies/service-proxies';
import { SetupDialog } from '../setup/setup-dialog';

/** Something that the visit costs on top of its price. */
@Component({
    templateUrl: './charge-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe],
})
export class ChargeDialogComponent extends SetupDialog {
    appointmentId: number;
    description = '';
    amount: number | null = null;

    private readonly key = new RequestKey();
    private readonly service = inject(AppointmentPaymentServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    save(): void {
        const content = { appointmentId: this.appointmentId, description: this.description, amount: this.amount };
        this.submit(
            this.service.addCharge(new AddChargeDto({ ...content, key: this.key.for(content) })),
            'ChargeAdded'
        );
    }
}

import { ChangeDetectionStrategy, Component, inject, Injector } from '@angular/core';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { PaymentInstructionsDto, PlanServiceProxy } from '@shared/service-proxies/service-proxies';
import { SetupDialog } from '../setup/setup-dialog';

/** Where doctors transfer the price of their plan to. */
@Component({
    templateUrl: './payment-instructions-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe],
})
export class PaymentInstructionsDialogComponent extends SetupDialog {
    textAr = '';
    textEn = '';
    private readonly service = inject(PlanServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    save(): void {
        const { textAr, textEn } = this;
        this.submit(this.service.updatePaymentInstructions(new PaymentInstructionsDto({ textAr, textEn })));
    }
}

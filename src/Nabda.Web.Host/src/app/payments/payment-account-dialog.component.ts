import { ChangeDetectionStrategy, Component, inject, Injector, OnInit } from '@angular/core';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    ClinicPaymentMethod,
    PaymentAccountDto,
    PaymentAccountInputDto,
    PaymentAccountServiceProxy,
} from '@shared/service-proxies/service-proxies';
import { SetupDialog } from '../setup/setup-dialog';

@Component({
    templateUrl: './payment-account-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe],
})
export class PaymentAccountDialogComponent extends SetupDialog implements OnInit {
    /** None for a new one. */
    account?: PaymentAccountDto;

    readonly methods = [ClinicPaymentMethod.Wallet, ClinicPaymentMethod.InstaPay];
    readonly ClinicPaymentMethod = ClinicPaymentMethod;
    method = ClinicPaymentMethod.Wallet;
    accountNumber = '';
    accountName = '';
    isActive = true;
    monthlyLimit: number | null = null;

    private readonly service = inject(PaymentAccountServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit(): void {
        if (this.account) {
            const { method, accountNumber, accountName, isActive, monthlyLimit } = this.account;
            Object.assign(this, { method, accountNumber, accountName, isActive, monthlyLimit });
        }
    }

    save(): void {
        const content = {
            method: this.method,
            accountNumber: this.accountNumber,
            accountName: this.accountName,
            isActive: this.isActive,
            monthlyLimit: this.monthlyLimit ?? undefined,
        };
        this.submit(
            this.account
                ? this.service.update(new PaymentAccountDto({ ...content, id: this.account.id }))
                : this.service.create(new PaymentAccountInputDto(content))
        );
    }
}

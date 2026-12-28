import { ChangeDetectionStrategy, Component, inject, Injector } from '@angular/core';
import { map, Observable } from 'rxjs';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { LoadedPage } from '@shared/loaded-page';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    ClinicPaymentMethod,
    PaymentAccountDto,
    PaymentAccountServiceProxy,
} from '@shared/service-proxies/service-proxies';
import { SetupDialogs } from '../setup/setup-dialogs.service';
import { PaymentAccountDialogComponent } from './payment-account-dialog.component';

/** Where patients send deposits: a part of the booking settings. */
@Component({
    selector: 'app-payment-accounts',
    templateUrl: './payment-accounts.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [LocalizePipe, PageStateComponent],
})
export class PaymentAccountsComponent extends LoadedPage<PaymentAccountDto[]> {
    readonly ClinicPaymentMethod = ClinicPaymentMethod;

    private readonly service = inject(PaymentAccountServiceProxy);
    private readonly dialogs = inject(SetupDialogs);

    constructor(injector: Injector) {
        super(injector);
    }

    edit(account?: PaymentAccountDto): void {
        this.dialogs.open(PaymentAccountDialogComponent, { account }, () => this.reload());
    }

    remove(account: PaymentAccountDto): void {
        this.ask('DeleteQuestion', account.accountNumber, () =>
            this.run(this.service.delete(account.id), 'SuccessfullyDeleted')
        );
    }

    protected load(): Observable<PaymentAccountDto[]> {
        return this.service.getAll().pipe(map((result) => result.items));
    }
}

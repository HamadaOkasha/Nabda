import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, Injector } from '@angular/core';
import { map, Observable } from 'rxjs';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { LoadedPage } from '@shared/loaded-page';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    ClinicPaymentMethod,
    PaymentAccountServiceProxy,
    PaymentAccountUsageDto,
    SetPaymentAccountActiveDto,
} from '@shared/service-proxies/service-proxies';
import { SetupDialogs } from '../setup/setup-dialogs.service';
import { PaymentAccountDialogComponent } from './payment-account-dialog.component';

/** Where patients send deposits: a part of the booking settings. */
@Component({
    selector: 'app-payment-accounts',
    templateUrl: './payment-accounts.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [DecimalPipe, LocalizePipe, PageStateComponent],
})
export class PaymentAccountsComponent extends LoadedPage<PaymentAccountUsageDto[]> {
    readonly ClinicPaymentMethod = ClinicPaymentMethod;
    readonly hasLimit = computed(() => !!this.data()?.some((account) => account.monthlyLimit));
    readonly noneVisible = computed(
        () => !!this.data()?.length && this.data().every((account) => !account.isActive || account.isLimitReached)
    );

    private readonly service = inject(PaymentAccountServiceProxy);
    private readonly dialogs = inject(SetupDialogs);

    constructor(injector: Injector) {
        super(injector);
    }

    edit(account?: PaymentAccountUsageDto): void {
        this.dialogs.open(PaymentAccountDialogComponent, { account }, () => this.reload());
    }

    setActive(account: PaymentAccountUsageDto, isActive: boolean): void {
        this.run(
            this.service.setActive(new SetPaymentAccountActiveDto({ id: account.id, isActive })),
            !isActive ? 'AccountPausedNow' : account.isLimitReached ? 'AccountLimitReached' : 'AccountResumedNow'
        );
    }

    remove(account: PaymentAccountUsageDto): void {
        this.ask('DeleteQuestion', account.accountNumber, () =>
            this.run(this.service.delete(account.id), 'SuccessfullyDeleted')
        );
    }

    protected load(): Observable<PaymentAccountUsageDto[]> {
        return this.service.getAll().pipe(map((result) => result.items));
    }
}

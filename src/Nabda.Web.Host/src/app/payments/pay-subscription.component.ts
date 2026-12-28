import { ChangeDetectionStrategy, Component, inject, Injector, output } from '@angular/core';
import { Observable } from 'rxjs';
import { tap } from 'rxjs/operators';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { LoadedPage } from '@shared/loaded-page';
import { DayPipe, InstantPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    DoctorPaymentServiceProxy,
    PaymentOptionsDto,
    PaymentRequestStatus,
    PlatformPaymentMethod,
    SentPaymentDto,
} from '@shared/service-proxies/service-proxies';
import { StoredFiles } from '@shared/stored-files';
import { SetupDialogs } from '../setup/setup-dialogs.service';
import { ReceiptDialogComponent } from './receipt-dialog.component';

/** How a doctor pays Nabda, for the first time or to renew: the prices, where to transfer, and the last receipt. */
@Component({
    selector: 'app-pay-subscription',
    templateUrl: './pay-subscription.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [DayPipe, InstantPipe, LocalizePipe, PageStateComponent],
})
export class PaySubscriptionComponent extends LoadedPage<PaymentOptionsDto> {
    /** The page around it shows the status too. */
    readonly sent = output<void>();

    readonly PaymentRequestStatus = PaymentRequestStatus;
    readonly PlatformPaymentMethod = PlatformPaymentMethod;
    readonly isArabic = abp.localization.currentLanguage.name === 'ar';

    private readonly service = inject(DoctorPaymentServiceProxy);
    private readonly files = inject(StoredFiles);
    private readonly dialogs = inject(SetupDialogs);

    constructor(injector: Injector) {
        super(injector);
    }

    instructionsOf({ instructions }: PaymentOptionsDto): string {
        return this.isArabic ? instructions.textAr : instructions.textEn;
    }

    send(options: PaymentOptionsDto): void {
        this.dialogs
            .open(ReceiptDialogComponent, { options }, () => this.sent.emit())
            .onHidden.subscribe(() => this.reload());
    }

    openReceipt(request: SentPaymentDto): void {
        this.files.download(request.receiptFileId, this.l('ReceiptFile')).subscribe({
            error: () => this.notify.error(this.l('LoadFailed')),
        });
    }

    protected load(): Observable<PaymentOptionsDto> {
        return this.service.get().pipe(tap(({ plans }) => plans.sort((a, b) => a.monthlyPrice - b.monthlyPrice)));
    }
}

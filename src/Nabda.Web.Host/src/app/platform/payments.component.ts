import { ChangeDetectionStrategy, Component, inject, Injector, signal } from '@angular/core';
import { PaginatorModule } from 'primeng/paginator';
import { Observable } from 'rxjs';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { PagedPage } from '@shared/paged-page';
import { DayPipe, InstantPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    PaymentRequestDto,
    PaymentRequestDtoPagedResultDto,
    PaymentRequestServiceProxy,
    PaymentRequestStatus,
    PlatformPaymentMethod,
    RejectPaymentRequestInput,
} from '@shared/service-proxies/service-proxies';
import { StoredFiles } from '@shared/stored-files';
import { SetupDialogs } from '../setup/setup-dialogs.service';
import { PaymentDialogComponent } from './payment-dialog.component';
import { ReasonDialogComponent } from './reason-dialog.component';

/** The receipts that doctors sent, to compare with the money that arrived. */
@Component({
    templateUrl: './payments.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [DayPipe, InstantPipe, LocalizePipe, PageStateComponent, PaginatorModule],
})
export class PaymentsComponent extends PagedPage<PaymentRequestDto> {
    readonly PaymentRequestStatus = PaymentRequestStatus;
    readonly PlatformPaymentMethod = PlatformPaymentMethod;
    readonly statuses = [PaymentRequestStatus.Pending, PaymentRequestStatus.Confirmed, PaymentRequestStatus.Rejected];
    readonly isArabic = abp.localization.currentLanguage.name === 'ar';
    readonly status = signal(PaymentRequestStatus.Pending);

    private readonly service = inject(PaymentRequestServiceProxy);
    private readonly files = inject(StoredFiles);
    private readonly dialogs = inject(SetupDialogs);

    constructor(injector: Injector) {
        super(injector);
    }

    setStatus(status: PaymentRequestStatus): void {
        this.status.set(status);
        this.changePage(0);
    }

    openReceipt(request: PaymentRequestDto): void {
        this.files.download(request.receiptFileId, this.l('ReceiptFile')).subscribe({
            error: () => this.notify.error(this.l('LoadFailed')),
        });
    }

    confirm(request: PaymentRequestDto): void {
        this.dialogs
            .open(PaymentDialogComponent, { request }, () => {})
            // Loaded again when it failed too: another employee may have done it
            .onHidden.subscribe(() => this.reload());
    }

    reject({ id, rowVersion, doctorName }: PaymentRequestDto): void {
        const act = (reason: string) => this.service.reject(new RejectPaymentRequestInput({ id, rowVersion, reason }));
        const initialState = { heading: this.l('RejectPaymentOf', doctorName), hint: this.l('RejectPaymentHint'), act };
        this.dialogs.open(ReasonDialogComponent, initialState, () => {}).onHidden.subscribe(() => this.reload());
    }

    protected fetch(max: number, skip: number): Observable<PaymentRequestDtoPagedResultDto> {
        return this.service.getAll(this.status(), max, skip);
    }
}

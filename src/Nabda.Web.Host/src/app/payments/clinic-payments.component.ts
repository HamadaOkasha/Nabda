import { ChangeDetectionStrategy, Component, inject, Injector, signal } from '@angular/core';
import { PaginatorModule } from 'primeng/paginator';
import { Observable } from 'rxjs';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { PagedPage } from '@shared/paged-page';
import { DayPipe, InstantPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    AppointmentPaymentReview,
    AppointmentPaymentServiceProxy,
    AppointmentStatus,
    ClinicPaymentMethod,
    PaymentDto,
    PaymentDtoPagedResultDto,
    PaymentListFilter,
    RejectPaymentDto,
} from '@shared/service-proxies/service-proxies';
import { StoredFiles } from '@shared/stored-files';
import { STATUS_BADGES } from '../appointments/appointment-status';
import { ReasonDialogComponent } from '../platform/reason-dialog.component';
import { SetupDialogs } from '../setup/setup-dialogs.service';
import { MoneyDialogComponent } from './money-dialog.component';
import { REVIEW_BADGES } from './payment-status';

/** What patients transferred, to compare with the money that arrived, and what has to go back. */
@Component({
    templateUrl: './clinic-payments.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [DayPipe, InstantPipe, LocalizePipe, PageStateComponent, PaginatorModule],
})
export class ClinicPaymentsComponent extends PagedPage<PaymentDto> {
    readonly PaymentListFilter = PaymentListFilter;
    readonly AppointmentPaymentReview = AppointmentPaymentReview;
    readonly AppointmentStatus = AppointmentStatus;
    readonly ClinicPaymentMethod = ClinicPaymentMethod;
    readonly filters = [PaymentListFilter.Waiting, PaymentListFilter.RefundDue, PaymentListFilter.All];
    readonly filter = signal(PaymentListFilter.Waiting);
    readonly reviewBadges = REVIEW_BADGES;
    readonly statusBadges = STATUS_BADGES;
    readonly canVerify = this.isGranted('Clinic.Payments.Verify');
    readonly canRefund = this.isGranted('Clinic.Payments.Refund');

    private readonly service = inject(AppointmentPaymentServiceProxy);
    private readonly files = inject(StoredFiles);
    private readonly dialogs = inject(SetupDialogs);

    constructor(injector: Injector) {
        super(injector);
    }

    setFilter(filter: PaymentListFilter): void {
        this.filter.set(filter);
        this.changePage(0);
    }

    openReceipt(payment: PaymentDto): void {
        this.files.download(payment.receiptFileId, this.l('ReceiptFile')).subscribe({
            error: () => this.notify.error(this.l('LoadFailed')),
        });
    }

    accept(payment: PaymentDto): void {
        this.openMoney({ kind: 'accept', payment, patientName: payment.patientName, max: payment.totalPrice });
    }

    refund(payment: PaymentDto): void {
        const max = payment.amount - payment.refunded;
        this.openMoney({ kind: 'refund', payment, patientName: payment.patientName, max });
    }

    reject({ id, patientName }: PaymentDto): void {
        const act = (reason: string) => this.service.reject(new RejectPaymentDto({ id, reason }));
        const heading = this.l('RejectPaymentOf', patientName);
        const initialState = { heading, hint: this.l('RejectReceiptHint'), act };
        // Loaded again when it failed too: a colleague may have done it
        this.dialogs.open(ReasonDialogComponent, initialState, () => {}).onHidden.subscribe(() => this.reload());
    }

    protected fetch(max: number, skip: number): Observable<PaymentDtoPagedResultDto> {
        return this.service.getAll(this.filter(), max, skip);
    }

    private openMoney(initialState: Partial<MoneyDialogComponent>): void {
        this.dialogs.open(MoneyDialogComponent, initialState, () => {}).onHidden.subscribe(() => this.reload());
    }
}

import { ChangeDetectionStrategy, Component, computed, inject, Injector, OnInit, signal } from '@angular/core';
import { Observable } from 'rxjs';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { RequestKey } from '@shared/helpers/request-key';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    AcceptPaymentDto,
    AppointmentPaymentServiceProxy,
    ClinicPaymentMethod,
    PaymentAccountOptionDto,
    PaymentDto,
    RecordPaymentDto,
    RefundPaymentDto,
} from '@shared/service-proxies/service-proxies';
import { SetupDialog } from '../setup/setup-dialog';

/** Money that came or went: accepting a transfer, recording a payment, or giving money back. */
@Component({
    templateUrl: './money-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe],
})
export class MoneyDialogComponent extends SetupDialog implements OnInit {
    kind: 'accept' | 'record' | 'refund';
    patientName = '';
    /** Of a new payment. */
    appointmentId?: number;
    /** To accept or to give back. */
    payment?: PaymentDto;
    /** The most that can be entered. */
    max: number;

    readonly ClinicPaymentMethod = ClinicPaymentMethod;
    readonly methods = [ClinicPaymentMethod.Cash, ClinicPaymentMethod.Wallet, ClinicPaymentMethod.InstaPay];
    readonly method = signal<ClinicPaymentMethod | null>(null);
    /** Of the chosen method. */
    readonly accounts = computed(() => this.allAccounts().filter((account) => account.method === this.method()));
    accountId: number | null = null;
    readonly isAccountSaid = signal(false);
    amount: number | null = null;
    referenceNumber = '';
    reason = '';

    private readonly allAccounts = signal<PaymentAccountOptionDto[]>([]);
    private readonly key = new RequestKey();
    private readonly service = inject(AppointmentPaymentServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    get title(): string {
        return { accept: 'AcceptPaymentOf', record: 'RecordPaymentOf', refund: 'RefundOf' }[this.kind];
    }

    ngOnInit(): void {
        this.amount = this.max;
        if (this.kind === 'accept') {
            this.amount = this.payment.amount;
            this.referenceNumber = this.payment.referenceNumber;
        }
        // Money goes back the way it came, if it can
        this.method.set(this.payment?.method ?? ClinicPaymentMethod.Cash);
        if (this.kind !== 'refund') {
            this.service.getAccounts().subscribe((result) => {
                this.allAccounts.set(result.items);
                this.pickAccount();
            });
        }
    }

    setMethod(method: ClinicPaymentMethod): void {
        this.method.set(method);
        this.pickAccount();
    }

    save(): void {
        const messages = { accept: 'PaymentAccepted', record: 'PaymentRecorded', refund: 'RefundRecorded' };
        this.submit(this.send(), messages[this.kind]);
    }

    /** What the patient said. If they did not, or it was deleted, staff choose: a guess could fill up a wrong account. */
    private pickAccount(): void {
        const accounts = this.accounts();
        const said = accounts.find((account) => account.id === this.payment?.paymentAccountId);
        const only = this.kind === 'record' && accounts.length === 1 ? accounts[0] : null;
        this.accountId = (said ?? only)?.id ?? null;
        this.isAccountSaid.set(!!said);
    }

    private send(): Observable<void> {
        const content = {
            method: this.method(),
            amount: this.amount,
            referenceNumber: this.method() === ClinicPaymentMethod.Cash ? undefined : this.referenceNumber,
        };
        const paymentAccountId = this.accountId ?? undefined;
        const key = this.key.for({ ...content, paymentAccountId, reason: this.reason });
        switch (this.kind) {
            case 'accept':
                return this.service.accept(
                    new AcceptPaymentDto({
                        id: this.payment.id,
                        amount: this.amount,
                        referenceNumber: this.referenceNumber,
                        paymentAccountId,
                    })
                );
            case 'record':
                return this.service.record(
                    new RecordPaymentDto({ ...content, paymentAccountId, key, appointmentId: this.appointmentId })
                );
            case 'refund':
                return this.service.refund(
                    new RefundPaymentDto({ ...content, key, id: this.payment.id, reason: this.reason })
                );
        }
    }
}

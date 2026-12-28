import { ChangeDetectionStrategy, Component, computed, inject, Injector, OnInit, signal } from '@angular/core';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { today } from '@shared/helpers/dates';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    ActivateClinicInput,
    ClinicActivationServiceProxy,
    ClinicDto,
    ClinicStage,
    ConfirmPaymentRequestInput,
    PaymentInput,
    PaymentRequestDto,
    PaymentRequestServiceProxy,
    PlanDto,
    PlanServiceProxy,
    PlatformPaymentMethod,
    RenewSubscriptionInput,
} from '@shared/service-proxies/service-proxies';
import { priceOf } from '../payments/price-of';
import { SetupDialog } from '../setup/setup-dialog';

/**
 * Records a payment that was made outside the system. The first one opens the clinic, and the next ones renew it. It is
 * entered by hand for a clinic, or starts from what the doctor sent.
 */
@Component({
    templateUrl: './payment-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe],
})
export class PaymentDialogComponent extends SetupDialog implements OnInit {
    /** One of the two. */
    clinic?: ClinicDto;
    request?: PaymentRequestDto;

    readonly PlatformPaymentMethod = PlatformPaymentMethod;
    readonly today = today();
    methods = [
        PlatformPaymentMethod.Cash,
        PlatformPaymentMethod.InstaPay,
        PlatformPaymentMethod.Wallet,
        PlatformPaymentMethod.BankTransfer,
        PlatformPaymentMethod.Free,
    ];
    readonly isArabic = abp.localization.currentLanguage.name === 'ar';

    readonly plans = signal<PlanDto[] | null>(null);
    readonly planId = signal<number | null>(null);
    readonly months = signal<number | null>(1);
    readonly method = signal<PlatformPaymentMethod | null>(null);
    readonly amount = signal<number | null>(null);
    readonly expected = computed(() =>
        priceOf(
            this.find(this.planId()),
            this.months(),
            this.find(this.request ? this.request.currentPlanId : this.clinic.planId),
            (this.request ?? this.clinic).monthsToTopUp
        )
    );
    readonly isFree = computed(() => this.method() === PlatformPaymentMethod.Free);
    readonly needsReference = computed(
        () => this.method() !== null && !this.isFree() && this.method() !== PlatformPaymentMethod.Cash
    );
    readonly needsNote = computed(() => (this.isFree() ? 0 : (this.amount() ?? this.expected())) < this.expected());
    referenceNumber = '';
    paidOn = this.today;
    note = '';

    private readonly service = inject(ClinicActivationServiceProxy);
    private readonly requests = inject(PaymentRequestServiceProxy);
    private readonly planService = inject(PlanServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    get isFirst(): boolean {
        return this.request ? this.request.isFirst : this.clinic.stage === ClinicStage.WaitingForPayment;
    }

    get heading(): string {
        return this.request ? 'ConfirmPayment' : this.isFirst ? 'OpenClinic' : 'RenewSubscription';
    }

    get hint(): string {
        return this.request ? 'ConfirmPaymentHint' : this.isFirst ? 'OpenClinicHint' : 'RenewClinicHint';
    }

    ngOnInit(): void {
        const planId = this.request?.planId ?? this.clinic?.planId;
        if (this.request) {
            const others = [PlatformPaymentMethod.Cash, PlatformPaymentMethod.Free];
            this.methods = this.methods.filter((method) => !others.includes(method)); // A receipt has a reference
        }
        this.planService.getAll().subscribe({
            next: ({ items }) => {
                // A clinic keeps its plan when it is no longer on sale
                const known = [planId, this.request?.currentPlanId];
                this.plans.set(
                    items.filter((plan) => known.includes(plan.id) || (plan.isActive && !this.request))
                );
                this.setPlan(planId ?? null);
                if (this.request) {
                    this.months.set(this.request.months);
                    this.method.set(this.request.method);
                    this.amount.set(this.request.amount);
                    this.referenceNumber = this.request.referenceNumber;
                    this.paidOn = this.request.paidOn;
                }
            },
            error: () => this.close(),
        });
    }

    setPlan(id: number | null): void {
        this.planId.set(id);
        this.amount.set(this.expected());
    }

    setMonths(months: number | null): void {
        this.months.set(months);
        this.amount.set(this.expected());
    }

    private find(id: number | undefined): PlanDto | undefined {
        return this.plans()?.find((plan) => plan.id === id);
    }

    nameOf(plan: PlanDto): string {
        return this.isArabic ? plan.nameAr : plan.nameEn;
    }

    save(): void {
        const payment = new PaymentInput({
            months: this.months(),
            method: this.method(),
            referenceNumber: this.needsReference() ? this.referenceNumber : undefined,
            amount: this.isFree() ? 0 : this.amount(),
            paidOn: this.paidOn,
            note: this.note || undefined,
        });
        if (this.request) {
            const { id, rowVersion } = this.request;
            this.submit(this.requests.confirm(new ConfirmPaymentRequestInput({ id, rowVersion, payment })));
            return;
        }
        const { applicationId, applicationRowVersion, subscriptionId, subscriptionRowVersion } = this.clinic;
        this.submit(
            this.isFirst
                ? this.service.activate(
                      new ActivateClinicInput({
                          applicationId,
                          rowVersion: applicationRowVersion,
                          planId: this.planId(),
                          payment,
                      })
                  )
                : this.service.renew(
                      new RenewSubscriptionInput({
                          subscriptionId,
                          rowVersion: subscriptionRowVersion,
                          planId: this.planId(),
                          payment,
                      })
                  )
        );
    }
}

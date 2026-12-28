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
    PaymentInput,
    PlanDto,
    PlanServiceProxy,
    PlatformPaymentMethod,
    RenewSubscriptionInput,
} from '@shared/service-proxies/service-proxies';
import { SetupDialog } from '../setup/setup-dialog';

/** Records a payment that was made outside the system. The first one opens the clinic, and the next ones renew it. */
@Component({
    templateUrl: './payment-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe],
})
export class PaymentDialogComponent extends SetupDialog implements OnInit {
    clinic: ClinicDto;

    readonly PlatformPaymentMethod = PlatformPaymentMethod;
    readonly methods = [
        PlatformPaymentMethod.Cash,
        PlatformPaymentMethod.InstaPay,
        PlatformPaymentMethod.Wallet,
        PlatformPaymentMethod.BankTransfer,
        PlatformPaymentMethod.Free,
    ];
    readonly today = today();
    readonly isArabic = abp.localization.currentLanguage.name === 'ar';

    readonly plans = signal<PlanDto[] | null>(null);
    readonly planId = signal<number | null>(null);
    readonly months = signal<number | null>(1);
    readonly method = signal<PlatformPaymentMethod | null>(null);
    readonly amount = signal<number | null>(null);
    readonly expected = computed(() => {
        const plan = this.plans()?.find((p) => p.id === this.planId());
        // In piastres, because 299.9 * 3 is not exactly 899.7 here
        return plan && this.months() ? (Math.round(plan.monthlyPrice * 100) * this.months()) / 100 : null;
    });
    readonly isFree = computed(() => this.method() === PlatformPaymentMethod.Free);
    readonly needsReference = computed(
        () => this.method() !== null && !this.isFree() && this.method() !== PlatformPaymentMethod.Cash
    );
    readonly needsNote = computed(() => (this.isFree() ? 0 : (this.amount() ?? this.expected())) < this.expected());
    referenceNumber = '';
    paidOn = this.today;
    note = '';

    private readonly service = inject(ClinicActivationServiceProxy);
    private readonly planService = inject(PlanServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    get isFirst(): boolean {
        return this.clinic.stage === ClinicStage.WaitingForPayment;
    }

    ngOnInit(): void {
        this.planService.getAll().subscribe({
            next: ({ items }) => {
                // A clinic keeps its plan when it is no longer on sale
                this.plans.set(items.filter((plan) => (this.isFirst ? plan.isActive : plan.id === this.clinic.planId)));
                this.setPlan(this.isFirst ? null : this.clinic.planId);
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
                      new RenewSubscriptionInput({ subscriptionId, rowVersion: subscriptionRowVersion, payment })
                  )
        );
    }
}

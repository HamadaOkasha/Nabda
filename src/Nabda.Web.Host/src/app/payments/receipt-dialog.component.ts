import { ChangeDetectionStrategy, Component, computed, inject, Injector, OnInit, signal } from '@angular/core';
import { from } from 'rxjs';
import { switchMap } from 'rxjs/operators';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { today } from '@shared/helpers/dates';
import { shrinkImage } from '@shared/helpers/shrink-image';
import { DayPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    DoctorUploadServiceProxy,
    PaymentOptionsDto,
    PlanDto,
    PlatformPaymentMethod,
} from '@shared/service-proxies/service-proxies';
import { SetupDialog } from '../setup/setup-dialog';
import { isLowerPlan, priceOf } from './price-of';

const MAX_SIDE = 2000;
const SMALL_ENOUGH = 1024 * 1024;

/** The transfer that a doctor has made, with its receipt. */
@Component({
    templateUrl: './receipt-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, DayPipe, LocalizePipe],
})
export class ReceiptDialogComponent extends SetupDialog implements OnInit {
    options: PaymentOptionsDto;

    readonly PlatformPaymentMethod = PlatformPaymentMethod;
    readonly methods = [
        PlatformPaymentMethod.InstaPay,
        PlatformPaymentMethod.Wallet,
        PlatformPaymentMethod.BankTransfer,
    ];
    readonly today = today();
    readonly isArabic = abp.localization.currentLanguage.name === 'ar';

    plans: PlanDto[] = [];
    current?: PlanDto;
    readonly planId = signal<number | null>(null);
    readonly months = signal<number | null>(1);
    readonly amount = signal<number | null>(null);
    readonly plan = computed(() => this.plans.find((p) => p.id === this.planId()));
    readonly expected = computed(() => priceOf(this.plan(), this.months(), this.current, this.options.monthsToTopUp));
    readonly file = signal<File | null>(null);
    readonly fileMissing = signal(false);
    method: PlatformPaymentMethod | null = null;
    referenceNumber = '';
    paidOn = this.today;

    private readonly uploads = inject(DoctorUploadServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit(): void {
        const { plans, currentPlanId, lowerPlansFrom } = this.options;
        this.current = plans.find((plan) => plan.id === currentPlanId);
        this.plans = plans.filter((plan) => !lowerPlansFrom || !isLowerPlan(plan, this.current));
        this.setPlan(this.current?.id ?? (this.plans.length === 1 ? this.plans[0].id : null));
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

    /** What moving to the chosen plan means, for a doctor who has another one. */
    changeHint(): string | null {
        if (!this.current || !this.plan() || this.plan() === this.current) {
            return null;
        }
        return isLowerPlan(this.plan(), this.current) ? 'LowerPlanHint' : 'HigherPlanHint';
    }

    choose(input: HTMLInputElement): void {
        if (input.files.length) {
            this.file.set(input.files[0]);
            this.fileMissing.set(false);
        }
    }

    save(): void {
        const file = this.file();
        this.fileMissing.set(!file);
        if (!file) {
            return;
        }

        this.submit(
            from(shrinkImage(file, MAX_SIDE, SMALL_ENOUGH)).pipe(
                switchMap((data) =>
                    this.uploads.paymentReceipt(
                        this.planId(),
                        this.months(),
                        this.method,
                        this.referenceNumber,
                        this.amount(),
                        this.paidOn,
                        { data, fileName: file.name }
                    )
                )
            ),
            'ReceiptSent'
        );
    }
}

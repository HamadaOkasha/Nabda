import { ChangeDetectionStrategy, Component, inject, Injector, OnInit, signal } from '@angular/core';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { injectDialogLoad } from '@shared/components/loader/dialog-load';
import { PulseLoaderComponent } from '@shared/components/loader/pulse-loader.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    BranchDto,
    FollowUpPolicyDto,
    FollowUpServiceProxy,
    PaymentPolicy,
    ServiceDto,
} from '@shared/service-proxies/service-proxies';
import { SetupDialog } from './setup-dialog';

/** What a visit of one service gives its patient. */
@Component({
    templateUrl: './follow-up-policy-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe, PulseLoaderComponent],
})
export class FollowUpPolicyDialogComponent extends SetupDialog implements OnInit {
    service: ServiceDto;
    name = '';
    branches: BranchDto[] = [];

    readonly policies = [PaymentPolicy.AtClinic, PaymentPolicy.Deposit, PaymentPolicy.Full];
    readonly PaymentPolicy = PaymentPolicy;
    /** Before the first payment there is no plan yet. */
    readonly isInPlan = !this.appSession.tenantId || this.feature.isEnabled('Nabda.FollowUps');
    readonly policy = signal<FollowUpPolicyDto | null>(null);
    readonly isEnabled = signal(false);
    readonly payment = signal(PaymentPolicy.AtClinic);
    readonly branchIds = signal<ReadonlySet<number>>(new Set());

    private readonly load = injectDialogLoad();
    private readonly api = inject(FollowUpServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit(): void {
        this.load(this.api.getPolicy(this.service.id), (policy) => {
            this.isEnabled.set(policy.isEnabled);
            this.payment.set(policy.paymentPolicy);
            this.branchIds.set(new Set(policy.branchIds));
            this.policy.set(policy);
        });
    }

    toggleBranch(id: number): void {
        const ids = new Set(this.branchIds());
        if (!ids.delete(id)) {
            ids.add(id);
        }
        this.branchIds.set(ids);
    }

    save(): void {
        const isDeposit = this.payment() === PaymentPolicy.Deposit;

        this.submit(
            this.api.updatePolicy(
                new FollowUpPolicyDto({
                    ...this.policy(),
                    isEnabled: this.isEnabled(),
                    paymentPolicy: this.payment(),
                    depositAmount: isDeposit ? this.policy().depositAmount : undefined,
                    branchIds: [...this.branchIds()],
                })
            )
        );
    }
}

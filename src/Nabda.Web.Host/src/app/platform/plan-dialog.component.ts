import { ChangeDetectionStrategy, Component, inject, Injector, OnInit } from '@angular/core';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { PlanDto, PlanServiceProxy, SavePlanInput } from '@shared/service-proxies/service-proxies';
import { SetupDialog } from '../setup/setup-dialog';

@Component({
    templateUrl: './plan-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe],
})
export class PlanDialogComponent extends SetupDialog implements OnInit {
    /** None for a new one. */
    plan?: PlanDto;

    input: Omit<Partial<SavePlanInput>, 'init' | 'toJSON'> = {
        id: 0,
        nameAr: '',
        nameEn: '',
        maxBranches: 1,
        maxReceptionists: 1,
        maxMonthlyMessages: 1000,
        medicalRecords: true,
        medicalAttachments: false,
        followUps: true,
        isActive: true,
        sortOrder: 0,
    };
    private readonly service = inject(PlanServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit(): void {
        if (this.plan) {
            this.input = { ...this.plan };
        }
    }

    save(): void {
        const input = SavePlanInput.fromJS({ ...this.input, sortOrder: this.input.sortOrder ?? 0 });
        this.submit(this.plan ? this.service.update(input) : this.service.create(input));
    }
}

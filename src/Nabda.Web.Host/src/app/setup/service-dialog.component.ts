import { ChangeDetectionStrategy, Component, inject, Injector, OnInit, signal } from '@angular/core';
import { of } from 'rxjs';
import { switchMap, tap } from 'rxjs/operators';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { ConfirmedChange } from '@shared/confirmed-change';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    BranchDto,
    CreateServiceDto,
    Gender,
    PaymentPolicy,
    ProcedureRequirementDto,
    ServiceDto,
    ServiceServiceProxy,
    ServiceType,
    SetServiceBranchesDto,
    UpdateServiceDto,
} from '@shared/service-proxies/service-proxies';
import { SetupDialog } from './setup-dialog';

@Component({
    templateUrl: './service-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe],
})
export class ServiceDialogComponent extends SetupDialog implements OnInit {
    /** None for a new one. */
    service?: ServiceDto;
    branches: BranchDto[] = [];

    readonly types = [ServiceType.Consultation, ServiceType.MedicalService, ServiceType.Procedure];
    readonly ServiceType = ServiceType;
    readonly policies = [PaymentPolicy.AtClinic, PaymentPolicy.Deposit, PaymentPolicy.Full];
    readonly PaymentPolicy = PaymentPolicy;
    readonly branchIds = signal<ReadonlySet<number>>(new Set());

    nameAr = '';
    nameEn = '';
    description = '';
    readonly type = signal(ServiceType.Consultation);
    price: number | null = null;
    durationMinutes: number | null = 15;
    bufferMinutes: number | null = 0;
    readonly policy = signal(PaymentPolicy.AtClinic);
    depositAmount: number | null = null;
    needsApproval = false;
    bookingEnabled = true;
    asked = new ProcedureRequirementDto();
    /** Null for everyone. */
    readonly gender = signal<Gender | null>(null);
    readonly genders = [Gender.Male, Gender.Female];
    readonly Gender = Gender;

    /** Kept after the first save, so that trying again never makes a second service. */
    private id?: number;
    private readonly api = inject(ServiceServiceProxy);
    private readonly confirmed = inject(ConfirmedChange);

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit(): void {
        const service = this.service;
        if (service) {
            this.id = service.id;
            this.nameAr = service.nameAr;
            this.nameEn = service.nameEn ?? '';
            this.description = service.description ?? '';
            this.type.set(service.type);
            this.asked = new ProcedureRequirementDto(service.requirements ?? undefined);
            this.gender.set(service.requirements?.gender ?? null);
            this.price = service.price;
            this.durationMinutes = service.durationMinutes;
            this.bufferMinutes = service.bufferMinutes;
            this.policy.set(service.paymentPolicy);
            this.depositAmount = service.depositAmount ?? null;
            this.needsApproval = service.needsApproval;
            this.bookingEnabled = service.bookingEnabled;
        }
        // Most services are given everywhere
        this.branchIds.set(new Set(service ? service.branchIds : this.branches.map((branch) => branch.id)));
    }

    toggleBranch(id: number): void {
        const ids = new Set(this.branchIds());
        if (!ids.delete(id)) {
            ids.add(id);
        }
        this.branchIds.set(ids);
    }

    override close(): void {
        super.close();
        if (!this.saving() && !this.service && this.id) {
            // Made, but its branches were not saved
            this.onSave.emit();
        }
    }

    save(): void {
        // Nobody is asked to pay in advance for what only the clinic books
        const policy = this.type() === ServiceType.Procedure ? PaymentPolicy.AtClinic : this.policy();
        const content = {
            nameAr: this.nameAr,
            nameEn: this.nameEn || undefined,
            description: this.description || undefined,
            type: this.type(),
            requirements: this.type() === ServiceType.Procedure ? this.readRequirements() : undefined,
            price: this.price,
            durationMinutes: this.durationMinutes,
            bufferMinutes: this.bufferMinutes ?? 0,
            paymentPolicy: policy,
            depositAmount: policy === PaymentPolicy.Deposit ? this.depositAmount : undefined,
            needsApproval: this.needsApproval,
            bookingEnabled: this.bookingEnabled,
        };
        const branchIds = [...this.branchIds()];

        this.submit(
            (this.id
                ? this.api.update(new UpdateServiceDto({ ...content, id: this.id }))
                : this.api.create(new CreateServiceDto(content))
            ).pipe(
                tap((saved) => (this.id = saved.id)),
                switchMap((saved) =>
                    this.isSame(saved.branchIds, branchIds)
                        ? of(undefined)
                        : this.confirmed.save((confirmedAppointmentCount) =>
                              this.api.setBranches(
                                  new SetServiceBranchesDto({ id: saved.id, branchIds, confirmedAppointmentCount })
                              )
                          )
                )
            )
        );
    }

    private readRequirements(): ProcedureRequirementDto {
        const gender = this.gender() ?? undefined;

        return new ProcedureRequirementDto({
            ...this.asked,
            minAge: this.asked.minAge ?? undefined,
            maxAge: this.asked.maxAge ?? undefined,
            gender,
            genderReason: gender ? this.asked.genderReason : undefined,
            referralRequired: !!this.asked.referralRequired,
        });
    }

    private isSame(a: number[], b: number[]): boolean {
        return a.length === b.length && a.every((id) => b.includes(id));
    }
}

import { ChangeDetectionStrategy, Component, inject, Injector, OnInit, signal } from '@angular/core';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    CreateStaffInput,
    StaffDto,
    StaffServiceProxy,
    UpdateStaffInput,
} from '@shared/service-proxies/service-proxies';
import { SetupDialog } from './setup-dialog';

/** What most receptionists need. Money and medical records are left for the doctor to give. */
const USUAL = ['Clinic.Appointments.', 'Clinic.Patients.', 'Clinic.Queue'];

@Component({
    templateUrl: './staff-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe],
})
export class StaffDialogComponent extends SetupDialog implements OnInit {
    /** None for a new one. */
    person?: StaffDto;
    grantable: string[] = [];

    readonly permissions = signal<ReadonlySet<string>>(new Set());
    name = '';
    phoneNumber = '';
    password = '';

    private readonly service = inject(StaffServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit(): void {
        this.name = this.person?.name ?? '';
        this.permissions.set(
            new Set(
                this.person?.permissions ??
                    this.grantable.filter((permission) => USUAL.some((start) => permission.startsWith(start)))
            )
        );
    }

    toggle(permission: string): void {
        const permissions = new Set(this.permissions());
        if (!permissions.delete(permission)) {
            permissions.add(permission);
        }
        this.permissions.set(permissions);
    }

    save(): void {
        const content = { name: this.name, permissions: [...this.permissions()] };
        this.submit(
            this.person
                ? this.service.update(new UpdateStaffInput({ ...content, id: this.person.id }))
                : this.service.create(
                      new CreateStaffInput({ ...content, phoneNumber: this.phoneNumber, password: this.password })
                  )
        );
    }
}

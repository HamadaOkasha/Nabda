import { ChangeDetectionStrategy, Component, inject, Injector } from '@angular/core';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { SetStaffPasswordInput, StaffDto, StaffServiceProxy } from '@shared/service-proxies/service-proxies';
import { SetupDialog } from './setup-dialog';

@Component({
    templateUrl: './staff-password-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe],
})
export class StaffPasswordDialogComponent extends SetupDialog {
    person: StaffDto;
    newPassword = '';

    private readonly service = inject(StaffServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    save(): void {
        this.submit(
            this.service.setPassword(new SetStaffPasswordInput({ id: this.person.id, newPassword: this.newPassword })),
            'PasswordChangedSuccessfully'
        );
    }
}

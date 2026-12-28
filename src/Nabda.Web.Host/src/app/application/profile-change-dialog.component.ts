import { ChangeDetectionStrategy, Component, inject, Injector, OnInit } from '@angular/core';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    DoctorApplicationDto,
    DoctorApplicationServiceProxy,
    DoctorTitle,
    PublicSpecialtyDto,
    RequestProfileChangeInput,
} from '@shared/service-proxies/service-proxies';
import { SetupDialog } from '../setup/setup-dialog';

/** What patients trust is reviewed again before it changes on the page. */
@Component({
    templateUrl: './profile-change-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe],
})
export class ProfileChangeDialogComponent extends SetupDialog implements OnInit {
    application: DoctorApplicationDto;
    specialties: PublicSpecialtyDto[] = [];

    readonly isArabic = abp.localization.currentLanguage.name === 'ar';
    readonly titles = [DoctorTitle.Specialist, DoctorTitle.Consultant];
    readonly DoctorTitle = DoctorTitle;
    fullName = '';
    specialtyId: number;
    doctorTitle?: DoctorTitle;
    licenseNumber = '';

    private readonly service = inject(DoctorApplicationServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit(): void {
        this.fullName = this.application.fullName;
        this.specialtyId = this.application.specialtyId;
    }

    save(): void {
        this.submit(
            this.service.requestProfileChange(
                new RequestProfileChangeInput({
                    fullName: this.fullName,
                    specialtyId: this.specialtyId,
                    title: this.doctorTitle,
                    licenseNumber: this.licenseNumber || undefined,
                })
            ),
            'ApplicationSent'
        );
    }
}

import { ChangeDetectionStrategy, Component, inject, Injector, OnInit } from '@angular/core';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    ApproveDoctorInput,
    ClinicActivationServiceProxy,
    ClinicDto,
    DoctorTitle,
} from '@shared/service-proxies/service-proxies';
import { SetupDialog } from '../setup/setup-dialog';

/** The last step before a clinic takes bookings. */
@Component({
    templateUrl: './approve-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe],
})
export class ApproveDialogComponent extends SetupDialog implements OnInit {
    clinic: ClinicDto;

    readonly DoctorTitle = DoctorTitle;
    readonly titles = [DoctorTitle.Specialist, DoctorTitle.Consultant];
    shownTitle: DoctorTitle | null = null;
    private readonly service = inject(ClinicActivationServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit(): void {
        this.shownTitle = this.clinic.requestedTitle ?? null;
    }

    save(): void {
        const { applicationId, applicationRowVersion: rowVersion } = this.clinic;
        this.submit(
            this.service.approve(
                new ApproveDoctorInput({ applicationId, rowVersion, title: this.shownTitle ?? undefined })
            )
        );
    }
}
